using System.Net;
using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Assets;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Storage;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Content;

/// <summary>The real private local store, with a test hook that runs before every write (to inject failures).</summary>
public sealed class HookedFileStore(IFileStore inner) : IFileStore
{
    public Func<string, Task>? BeforeWrite { get; set; }

    public async Task WriteAsync(string key, Stream content, CancellationToken cancellationToken = default)
    {
        if (BeforeWrite is { } hook)
        {
            await hook(key);
        }

        await inner.WriteAsync(key, content, cancellationToken);
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken = default) => inner.OpenReadAsync(key, cancellationToken);

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default) => inner.DeleteAsync(key, cancellationToken);
}

/// <summary>Own container and private storage directory; the store is <see cref="HookedFileStore"/> over <c>LocalFileStore</c>.</summary>
public sealed class ContentAssetCopyApiFactory : ContainersApiFactory
{
    public string StorageRoot { get; } = Path.Combine(Path.GetTempPath(), "lp-tests-storage-" + Guid.NewGuid().ToString("N"));

    public HookedFileStore Store => Services.GetRequiredService<HookedFileStore>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("FileStorage:Provider", "Local");
        builder.UseSetting("FileStorage:Local:RootPath", StorageRoot);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFileStore>();
            services.AddSingleton(provider => new HookedFileStore(new LocalFileStore(StorageRoot, provider.GetRequiredService<ILogger<LocalFileStore>>())));
            services.AddSingleton<IFileStore>(provider => provider.GetRequiredService<HookedFileStore>());
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (Directory.Exists(StorageRoot))
        {
            Directory.Delete(StorageRoot, recursive: true);
        }

        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// OB-61 part 2 against a DISPOSABLE database and a private temporary directory: a new version copies its source's
/// files to new objects (metadata and bytes preserved, verified, isolated from the source); a refused, failed or
/// conflicting creation leaves no version, no row and no object; the item detail lists the files of visible versions
/// only, as metadata without storage keys or paths.
/// </summary>
public sealed class ContentAssetCopyTests(ContentAssetCopyApiFactory factory) : IClassFixture<ContentAssetCopyApiFactory>
{
    private const string Items = "/api/v1/content/items";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    // ---------------------------------------------------------------- copying

    [Fact]
    public async Task NewVersion_CopiesEveryFile_ToNewObjects_PreservingMetadataAndBytes_AndStaysIsolated()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author);
        var files = new[]
        {
            (Bytes: ContentAssetTestKit.Pdf(70_000), Name: "Chapter 1.pdf"),
            (Bytes: ContentAssetTestKit.Png(5_000), Name: "diagram.png"),
            (Bytes: ContentAssetTestKit.Webp(3_000), Name: "চিত্র.webp"),
        };
        var sources = new List<ContentAssetResponse>();
        foreach (var (bytes, name) in files)
        {
            sources.Add(await UploadAsync(author, draft, 1, bytes, name));
        }

        var published = await PublishAsync(author, reviewer, draft);
        var objectsBefore = StoredObjects().Length;

        var withV2 = await ReadAsync<ContentItemDetailResponse>(await CreateVersionRawAsync(author, published, 1), HttpStatusCode.Created);
        var v1 = Version(withV2, 1);
        var v2 = Version(withV2, 2);

        // Same metadata, new identities, its own version, its own objects.
        Assert.Equal(sources.Select(Meta), v2.Assets.Select(Meta));
        Assert.Equal(sources.Select(source => source.Id), v1.Assets.Select(asset => asset.Id));
        Assert.All(v2.Assets, asset => Assert.Equal((v2.Id, author.UserId), (asset.VersionId, asset.CreatedBy)));
        Assert.Empty(v2.Assets.Select(asset => asset.Id).Intersect(sources.Select(source => source.Id)));
        Assert.Equal(objectsBefore + 3, StoredObjects().Length);
        Assert.Equal("0", _api.Db.Single(
            $"SELECT count(*) FROM content.version_assets a JOIN content.version_assets b ON a.storage_key = b.storage_key AND a.id <> b.id"));
        Assert.Empty(TemporaryFiles());
        for (var i = 0; i < files.Length; i++)
        {
            Assert.Equal(files[i].Bytes, await DownloadAsync(author, withV2, v2, v2.Assets[i].Id));
        }

        Assert.Equal("3", _api.Db.Single(
            $"SELECT changes ->> 'assetCount' FROM audit.audit_logs WHERE action = 'content.version_created' AND entity_id = '{v2.Id}'"));

        // Isolation: removing a file from the Draft and adding another leave the source untouched.
        using (var deleted = await _api.SendAsync(HttpMethod.Delete, $"{AssetsPath(withV2, v2)}/{v2.Assets[0].Id}", author))
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        await UploadAsync(author, withV2, 2, ContentAssetTestKit.Jpeg(100), "new.jpg");
        var after = await GetAsync(author, withV2.Item.Id);
        Assert.Equal(sources.Select(source => source.Id), Version(after, 1).Assets.Select(asset => asset.Id));
        Assert.Equal(files[0].Bytes, await DownloadAsync(author, after, Version(after, 1), sources[0].Id));
        Assert.Equal(["diagram.png", "চিত্র.webp", "new.jpg"], Version(after, 2).Assets.Select(asset => asset.FileName));
    }

    [Fact]
    public async Task NewVersion_FromASourceWithoutFiles_HasNone_AndStoresNothing()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var published = await PublishAsync(author, reviewer, await CreateAsync(author));
        var objects = StoredObjects();

        var withV2 = await ReadAsync<ContentItemDetailResponse>(await CreateVersionRawAsync(author, published, 1), HttpStatusCode.Created);

        Assert.Empty(Version(withV2, 2).Assets);
        Assert.Equal(objects, StoredObjects());
        Assert.Equal("False", _api.Db.Single($"SELECT changes ? 'assetCount' FROM audit.audit_logs WHERE action = 'content.version_created' AND entity_id = '{Version(withV2, 2).Id}'"));
    }

    [Fact]
    public async Task NewVersion_RefusedCallers_CopyNothing()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var outOfScope = await AdminAsync(Class9);
        var draft = await CreateAsync(author);
        await UploadAsync(author, draft, 1, ContentAssetTestKit.Pdf(1000), "a.pdf");
        var published = await PublishAsync(author, reviewer, draft);
        var objects = StoredObjects();
        var snapshot = Snapshot();

        await AssertProblemAsync(await CreateVersionRawAsync(outOfScope, published, 1), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        await AssertProblemAsync(await CreateVersionRawAsync(await TestSessions.CreateAsync(factory, SystemRoles.Student), published, 1), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"{Items}/{published.Item.Id}/versions", author,
            new CreateContentVersionRequest(Version(published, 1).Id, draft.Item.Version)), HttpStatusCode.Conflict, ContentErrorCodes.VersionConflict); // a stale item token
        ResetPermissions();
        GrantAcademicAdmin(Permissions.ContentReview);
        await AssertProblemAsync(await CreateVersionRawAsync(author, published, 1), HttpStatusCode.Forbidden, "auth.forbidden");

        Assert.Equal(objects, StoredObjects());
        Assert.Equal(snapshot, Snapshot());
    }

    [Fact]
    public async Task NewVersion_CopiesUpToTheLimit_AndRefusesASourceOverIt()
    {
        var (atLimit, author) = await PublishedWithFilesAsync(ContentAssetFiles.MaxPerVersion);
        var copied = await ReadAsync<ContentItemDetailResponse>(await CreateVersionRawAsync(author, atLimit, 1), HttpStatusCode.Created);
        Assert.Equal(20, Version(copied, 2).Assets.Count);

        // A source over the limit (only possible for older data, written here directly) is refused before any copy.
        var (overLimit, _) = await PublishedWithFilesAsync(1, author, (await TwoAdminsKeepingAsync(Class6)).Reviewer);
        var source = Version(overLimit, 1).Id;
        _api.Db.Execute("ALTER TABLE content.version_assets DISABLE TRIGGER trg_version_assets_require_draft");
        try
        {
            for (var i = 0; i < ContentAssetFiles.MaxPerVersion; i++)
            {
                // OB-61: every inserted key needs a live reservation (the attach trigger stays enabled).
                var key = $"content-assets/{Guid.NewGuid():N}";
                _api.Db.Execute($"SELECT content.reserve_asset_object('{key}', interval '1 hour')");
                _api.Db.Execute(
                    "INSERT INTO content.version_assets (id, version_id, kind, file_name, size_bytes, sha256, storage_key, created_by, created_at) " +
                    $"VALUES ('{Guid.NewGuid()}', '{source}', 'Pdf', 'old{i}.pdf', 1, decode(repeat('00', 32), 'hex'), '{key}', '{author.UserId}', now())");
            }
        }
        finally
        {
            _api.Db.Execute("ALTER TABLE content.version_assets ENABLE TRIGGER trg_version_assets_require_draft");
        }

        var objects = StoredObjects();
        var snapshot = Snapshot();
        await AssertProblemAsync(await CreateVersionRawAsync(author, overLimit, 1), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.AssetLimitReached);
        Assert.Equal(objects, StoredObjects());
        Assert.Equal(snapshot, Snapshot());
    }

    // ---------------------------------------------------------------- failures leave nothing

    [Fact]
    public async Task StorageFailure_MidCopy_Is503_AndRemovesTheCopiesAlreadyMade()
    {
        var (published, author) = await PublishedWithFilesAsync(3);
        var objects = StoredObjects();
        var snapshot = Snapshot();
        var writes = 0;
        factory.Store.BeforeWrite = _ => ++writes == 2 ? throw new FileStoreUnavailableException("injected") : Task.CompletedTask;
        try
        {
            await AssertProblemAsync(await CreateVersionRawAsync(author, published, 1), HttpStatusCode.ServiceUnavailable, ContentErrorCodes.AssetStorageUnavailable);
        }
        finally
        {
            factory.Store.BeforeWrite = null;
        }

        Assert.Equal(2, writes);
        Assert.Equal(objects, StoredObjects());
        Assert.Empty(TemporaryFiles());
        Assert.Equal(snapshot, Snapshot());

        // Nothing is stuck: the same request succeeds afterwards.
        Assert.Equal(3, Version(await ReadAsync<ContentItemDetailResponse>(await CreateVersionRawAsync(author, published, 1), HttpStatusCode.Created), 2).Assets.Count);
    }

    [Fact]
    public async Task DatabaseConflict_AfterTheCopy_IsRefused_AndRemovesEveryCopy()
    {
        var (published, author) = await PublishedWithFilesAsync(2);
        var objects = StoredObjects();
        var competing = Guid.NewGuid();
        var once = 0;
        factory.Store.BeforeWrite = _ =>
        {
            // A concurrent request creates a Draft between the copy and the final transaction.
            if (Interlocked.Increment(ref once) == 1)
            {
                _api.Db.Execute(
                    "INSERT INTO content.versions (id, item_id, number, state, author_id, source_version_id, created_at) " +
                    $"VALUES ('{competing}', '{published.Item.Id}', 2, 'Draft', '{author.UserId}', NULL, now())");
            }

            return Task.CompletedTask;
        };
        try
        {
            await AssertProblemAsync(await CreateVersionRawAsync(author, published, 1), HttpStatusCode.Conflict, ContentErrorCodes.OpenVersionExists);
        }
        finally
        {
            factory.Store.BeforeWrite = null;
        }

        Assert.Equal(objects, StoredObjects());
        Assert.Empty(TemporaryFiles());
        Assert.Equal([competing.ToString()], _api.Db.Column($"SELECT id::text FROM content.versions WHERE item_id = '{published.Item.Id}' AND number = 2"));
        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM content.version_assets WHERE version_id = '{competing}'"));
        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'content.version_created' AND (changes ->> 'sourceVersionId') = '{Version(published, 1).Id}'"));
    }

    [Fact]
    public async Task MissingSourceObject_Is503_AndCreatesNothing()
    {
        var (published, author) = await PublishedWithFilesAsync(2);
        var lost = _api.Db.Single($"SELECT storage_key FROM content.version_assets WHERE version_id = '{Version(published, 1).Id}' ORDER BY created_at DESC, id DESC LIMIT 1");
        File.Delete(ObjectPath(lost));
        var objects = StoredObjects();
        var snapshot = Snapshot();

        await AssertProblemAsync(await CreateVersionRawAsync(author, published, 1), HttpStatusCode.ServiceUnavailable, ContentErrorCodes.AssetStorageUnavailable);

        Assert.Equal(objects, StoredObjects());
        Assert.Equal(snapshot, Snapshot());
    }

    [Fact]
    public async Task CorruptedSourceObject_FailsIntegrityVerification_AndCreatesNothing()
    {
        var (published, author) = await PublishedWithFilesAsync(1);
        var key = _api.Db.Single($"SELECT storage_key FROM content.version_assets WHERE version_id = '{Version(published, 1).Id}'");
        var bytes = await File.ReadAllBytesAsync(ObjectPath(key));
        bytes[^1] ^= 0xFF; // same size, different content
        await File.WriteAllBytesAsync(ObjectPath(key), bytes);
        var objects = StoredObjects();
        var snapshot = Snapshot();

        using var response = await CreateVersionRawAsync(author, published, 1);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(factory.StorageRoot, body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("content-assets/", body, StringComparison.Ordinal);

        Assert.Equal(objects, StoredObjects());
        Assert.Empty(TemporaryFiles());
        Assert.Equal(snapshot, Snapshot());
    }

    // ---------------------------------------------------------------- item detail

    [Fact]
    public async Task Detail_ListsFilesOfVisibleVersionsOnly_AsMetadata_WithoutKeysOrPaths()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var otherAuthor = await AdminAsync(Class6);
        var (published, _) = await PublishedWithFilesAsync(1, author, reviewer);
        var withV2 = await ReadAsync<ContentItemDetailResponse>(await CreateVersionRawAsync(author, published, 1), HttpStatusCode.Created);
        var draftFile = await UploadAsync(author, withV2, 2, ContentAssetTestKit.Pdf(500), "draft-only.pdf");

        // The author sees both versions' files.
        var mine = await GetAsync(author, published.Item.Id);
        Assert.Equal(2, Version(mine, 2).Assets.Count);
        Assert.Contains(draftFile.Id, Version(mine, 2).Assets.Select(asset => asset.Id));

        // Another author and the reviewer see the Published version only, so never the Draft's files.
        foreach (var viewer in new[] { otherAuthor, reviewer })
        {
            var theirs = await GetAsync(viewer, published.Item.Id);
            var only = Assert.Single(theirs.Versions);
            Assert.Equal(1, only.Number);
            Assert.Single(only.Assets);
            Assert.DoesNotContain(draftFile.Id, theirs.Versions.SelectMany(version => version.Assets).Select(asset => asset.Id));
        }

        // After submit the reviewer sees the Submitted version's files.
        var submitted = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post,
            $"{Items}/{published.Item.Id}/versions/{Version(mine, 2).Id}/submit", author, new ContentVersionActionRequest(Version(mine, 2).Version)));
        Assert.Contains(draftFile.Id, Version(await GetAsync(reviewer, submitted.Item.Id), 2).Assets.Select(asset => asset.Id));

        // Raw JSON: metadata only, no storage key, no physical path.
        using var raw = await _api.SendAsync(HttpMethod.Get, $"{Items}/{published.Item.Id}", author);
        var json = await raw.Content.ReadAsStringAsync();
        Assert.Contains("\"assets\":[", json, StringComparison.Ordinal);
        Assert.DoesNotContain("storageKey", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("content-assets/", json, StringComparison.Ordinal);
        Assert.DoesNotContain(factory.StorageRoot, json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar), json.Replace("\\\\", "\\", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);

        // Outside the class scope and without content permissions, nothing at all.
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{published.Item.Id}", await AdminAsync(Class9)), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{published.Item.Id}", await TestSessions.CreateAsync(factory, SystemRoles.Student)),
            HttpStatusCode.Forbidden, "auth.forbidden");
    }

    // ---------------------------------------------------------------- helpers

    private static (string Kind, string FileName, long SizeBytes, string Sha256) Meta(ContentAssetResponse asset) =>
        (asset.Kind, asset.FileName, asset.SizeBytes, asset.Sha256);

    private async Task<(ContentItemDetailResponse Published, TestSessions.SignedIn Author)> PublishedWithFilesAsync(int count)
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        return await PublishedWithFilesAsync(count, author, reviewer);
    }

    private async Task<(ContentItemDetailResponse Published, TestSessions.SignedIn Author)> PublishedWithFilesAsync(
        int count, TestSessions.SignedIn author, TestSessions.SignedIn reviewer)
    {
        var draft = await CreateAsync(author);
        for (var i = 0; i < count; i++)
        {
            await UploadAsync(author, draft, 1, ContentAssetTestKit.Pdf(2_000 + i), $"file{i}.pdf");
        }

        return (await PublishAsync(author, reviewer, draft), author);
    }

    private async Task<ContentItemDetailResponse> PublishAsync(TestSessions.SignedIn author, TestSessions.SignedIn reviewer, ContentItemDetailResponse draft)
    {
        var submitted = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post,
            $"{Items}/{draft.Item.Id}/versions/{Version(draft, 1).Id}/submit", author, new ContentVersionActionRequest(Version(draft, 1).Version)));
        return await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post,
            $"{Items}/{draft.Item.Id}/versions/{Version(submitted, 1).Id}/approve-and-publish", reviewer, new ContentVersionActionRequest(Version(submitted, 1).Version)));
    }

    private Task<HttpResponseMessage> CreateVersionRawAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, int sourceNumber) =>
        _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions", caller, new CreateContentVersionRequest(Version(item, sourceNumber).Id, item.Item.Version));

    private async Task<ContentAssetResponse> UploadAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, int number, byte[] bytes, string name) =>
        await ReadAsync<ContentAssetResponse>(
            await ContentAssetTestKit.UploadAsync(factory, AssetsPath(item, Version(item, number)), caller, bytes, name), HttpStatusCode.Created);

    private async Task<byte[]> DownloadAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, ContentVersionResponse version, Guid assetId)
    {
        using var response = await _api.SendAsync(HttpMethod.Get, $"{AssetsPath(item, version)}/{assetId}", caller);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync();
    }

    private async Task<ContentItemDetailResponse> GetAsync(TestSessions.SignedIn caller, Guid itemId) =>
        await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"{Items}/{itemId}", caller));

    private static string AssetsPath(ContentItemDetailResponse item, ContentVersionResponse version) => $"{Items}/{item.Item.Id}/versions/{version.Id}/assets";

    private static ContentVersionResponse Version(ContentItemDetailResponse item, int number) => item.Versions.Single(version => version.Number == number);

    private string ObjectPath(string key) => Path.Combine(factory.StorageRoot, key.Replace('/', Path.DirectorySeparatorChar));

    private string[] StoredObjects()
    {
        var directory = Path.Combine(factory.StorageRoot, "content-assets");
        return Directory.Exists(directory) ? [.. Directory.GetFiles(directory).Select(path => Path.GetFileName(path)!).Order(StringComparer.Ordinal)] : [];
    }

    private string[] TemporaryFiles()
    {
        var directory = Path.Combine(factory.StorageRoot, ".tmp");
        return Directory.Exists(directory) ? Directory.GetFiles(directory) : [];
    }

    /// <summary>Versions, file rows and content audit events: what a refused or failed creation must leave alone.</summary>
    private string Snapshot() =>
        _api.Db.Single("SELECT count(*)::text FROM content.versions") + "|" +
        _api.Db.Single("SELECT count(*)::text || '#' || coalesce(string_agg(id::text, ',' ORDER BY id), '') FROM content.version_assets") + "|" +
        _api.Db.Single("SELECT count(*)::text FROM audit.audit_logs WHERE action LIKE 'content.%'");

    private async Task<(TestSessions.SignedIn Author, TestSessions.SignedIn Reviewer)> TwoAdminsAsync(params Guid[] classes)
    {
        ResetPermissions();
        GrantAcademicAdmin(Permissions.ContentAuthor, Permissions.ContentReview);
        return (await AdminAsync(classes), await AdminAsync(classes));
    }

    private async Task<TestSessions.SignedIn> AdminAsync(params Guid[] classes)
    {
        var admin = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        var granter = await TestSessions.CreateAsync(factory);
        TestClassAccess.Assign(_api.Db, admin, granter.UserId, classes);
        return admin;
    }

    /// <summary>A reviewer for the class without resetting the permissions of an author already signed in.</summary>
    private async Task<(TestSessions.SignedIn Author, TestSessions.SignedIn Reviewer)> TwoAdminsKeepingAsync(params Guid[] classes) =>
        (await AdminAsync(classes), await AdminAsync(classes));

    private void ResetPermissions() =>
        _api.Db.Execute($"DELETE FROM identity.role_permissions WHERE role_id = '{SystemRoles.AcademicAdminId}'");

    private void GrantAcademicAdmin(params string[] codes)
    {
        foreach (var code in codes)
        {
            _api.Db.Execute(
                "INSERT INTO identity.role_permissions (role_id, permission_id) " +
                $"VALUES ('{SystemRoles.AcademicAdminId}', '{Permissions.Catalog.Single(entry => entry.Code == code).Id}') ON CONFLICT DO NOTHING");
        }
    }

    private async Task<ContentItemDetailResponse> CreateAsync(TestSessions.SignedIn caller)
    {
        var language = _api.Db.Single("SELECT value #>> '{}' FROM platform.settings WHERE key = 'localization.default_language'");
        return await ReadAsync<ContentItemDetailResponse>(
            await _api.SendAsync(HttpMethod.Post, Items, caller, new CreateTextNoteRequest("Class", Class6, [new(language, "Title", "# Heading\n\nBody")])),
            HttpStatusCode.Created);
    }
}

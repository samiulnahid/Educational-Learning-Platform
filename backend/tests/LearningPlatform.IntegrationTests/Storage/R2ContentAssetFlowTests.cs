using System.Net;
using System.Security.Cryptography;
using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Storage;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Content;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Storage;

/// <summary>
/// The API configured with <c>FileStorage:Provider = R2</c> (validated at startup, credentials from a non-file source),
/// its store pointed at <see cref="FakeR2"/>; DISPOSABLE database.
/// </summary>
public sealed class R2ContentApiFactory : ContainersApiFactory
{
    public string TemporaryPath { get; } = Path.Combine(Path.GetTempPath(), "lp-r2-api-" + Guid.NewGuid().ToString("N"));

    public FakeR2 R2 { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("FileStorage:Provider", "R2");
        builder.UseSetting("FileStorage:R2:AccountId", FakeR2.AccountId);
        builder.UseSetting("FileStorage:R2:Bucket", FakeR2.Bucket);
        builder.UseSetting("FileStorage:R2:AccessKeyId", FakeR2.AccessKeyId);
        builder.UseSetting("FileStorage:R2:SecretAccessKey", FakeR2.SecretAccessKey);
        builder.UseSetting("FileStorage:R2:TemporaryPath", TemporaryPath);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFileStore>();
            services.AddSingleton<IFileStore>(provider => R2.Store(TemporaryPath, provider.GetRequiredService<ILogger<R2FileStore>>()));
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        R2.Dispose();
        if (Directory.Exists(TemporaryPath))
        {
            Directory.Delete(TemporaryPath, recursive: true);
        }

        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// OB-61 part 4: the unchanged content file rules over the R2 store. Upload, download, version copy (streamed and
/// SHA-256 verified, one new object per row) and delete work; a storage failure leaves no row, no object and no
/// temporary file; a copy that fails part-way removes what it copied and creates no version.
/// </summary>
public sealed class R2ContentAssetFlowTests(R2ContentApiFactory factory) : IClassFixture<R2ContentApiFactory>
{
    private const string Items = "/api/v1/content/items";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    [Fact]
    public async Task UploadDownloadCopyDelete_OverR2_KeepEveryRule()
    {
        var (author, reviewer) = await TwoAdminsAsync();
        var draft = await CreateAsync(author);
        var before = factory.R2.Objects.Count; // the bucket is shared by this class's tests
        var putsBefore = factory.R2.Requests.Count;
        var pdf = ContentAssetTestKit.Pdf(120_000);
        var png = ContentAssetTestKit.Png(4_000);
        var first = await UploadAsync(author, draft, 1, pdf, "notes.pdf");
        await UploadAsync(author, draft, 1, png, "diagram.png");

        // Stored under the generated keys, conditionally, with a matching Content-MD5; two new objects only.
        Assert.Equal(pdf, factory.R2.Objects[$"content-assets/{first.Id:N}"]);
        Assert.Equal(before + 2, factory.R2.Objects.Count);
        Assert.All(factory.R2.Requests.Skip(putsBefore).Where(request => request.Method == "PUT"), put =>
        {
            Assert.Equal("*", put.Headers["If-None-Match"]);
            Assert.Equal(Convert.ToBase64String(MD5.HashData(put.Body)), put.Headers["Content-MD5"]);
        });
        Assert.Equal(pdf, await DownloadAsync(author, draft, 1, first.Id));
        AssertNoTemporaryFile();

        // A new version copies each file to a new object, verified; the source objects stay.
        var published = await PublishAsync(author, reviewer, draft);
        var withV2 = await ReadAsync<ContentItemDetailResponse>(await CreateVersionRawAsync(author, published), HttpStatusCode.Created);
        var v2 = Version(withV2, 2);
        Assert.Equal(before + 4, factory.R2.Objects.Count);
        Assert.Equal(pdf, await DownloadAsync(author, withV2, 2, v2.Assets[0].Id));
        Assert.Equal(png, await DownloadAsync(author, withV2, 2, v2.Assets[1].Id));

        // Removing a file from the Draft deletes only its own object.
        using (var deleted = await _api.SendAsync(HttpMethod.Delete, $"{AssetsPath(withV2, 2)}/{v2.Assets[0].Id}", author))
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        Assert.False(factory.R2.Objects.ContainsKey($"content-assets/{v2.Assets[0].Id:N}"));
        Assert.Equal(pdf, await DownloadAsync(author, withV2, 1, first.Id));
        Assert.DoesNotContain("content-assets/", await (await _api.SendAsync(HttpMethod.Get, $"{Items}/{withV2.Item.Id}", author)).Content.ReadAsStringAsync(), StringComparison.Ordinal);
        AssertNoTemporaryFile();
    }

    [Fact]
    public async Task Upload_WhenR2Fails_Is503_AndLeavesNoRowNoObjectNoTemporaryFile()
    {
        var (author, _) = await TwoAdminsAsync();
        var draft = await CreateAsync(author);
        var objects = factory.R2.Objects.Count;
        factory.R2.Override = request => request.Method == HttpMethod.Put ? FakeR2.Error(HttpStatusCode.ServiceUnavailable, "ServiceUnavailable") : null;
        try
        {
            await AssertProblemAsync(
                await ContentAssetTestKit.UploadAsync(factory, AssetsPath(draft, 1), author, ContentAssetTestKit.Pdf(5_000), "a.pdf"),
                HttpStatusCode.ServiceUnavailable,
                ContentErrorCodes.AssetStorageUnavailable);
        }
        finally
        {
            factory.R2.Override = null;
        }

        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM content.version_assets WHERE version_id = '{Version(draft, 1).Id}'"));
        Assert.Equal(objects, factory.R2.Objects.Count);
        AssertNoTemporaryFile();
    }

    [Fact]
    public async Task NewVersion_WhenACopyFailsPartWay_Is503_CreatesNoVersion_AndRemovesWhatItCopied()
    {
        var (author, reviewer) = await TwoAdminsAsync();
        var draft = await CreateAsync(author);
        for (var i = 0; i < 3; i++)
        {
            await UploadAsync(author, draft, 1, ContentAssetTestKit.Pdf(3_000 + i), $"f{i}.pdf");
        }

        var published = await PublishAsync(author, reviewer, draft);
        var objects = factory.R2.Objects.Keys.Order(StringComparer.Ordinal).ToArray();
        var puts = 0;
        factory.R2.Override = request => request.Method == HttpMethod.Put && Interlocked.Increment(ref puts) >= 3
            ? FakeR2.Error(HttpStatusCode.InternalServerError, "InternalError")
            : null;
        try
        {
            await AssertProblemAsync(await CreateVersionRawAsync(author, published), HttpStatusCode.ServiceUnavailable, ContentErrorCodes.AssetStorageUnavailable);
        }
        finally
        {
            factory.R2.Override = null;
        }

        Assert.Equal(objects, factory.R2.Objects.Keys.Order(StringComparer.Ordinal).ToArray()); // the two copies were removed
        Assert.Single((await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"{Items}/{published.Item.Id}", author))).Versions);
        AssertNoTemporaryFile();
    }

    // ---------------------------------------------------------------- helpers

    private void AssertNoTemporaryFile() =>
        Assert.True(!Directory.Exists(factory.TemporaryPath) || Directory.GetFiles(factory.TemporaryPath).Length == 0, "A temporary upload file was left behind.");

    private static ContentVersionResponse Version(ContentItemDetailResponse item, int number) => item.Versions.Single(version => version.Number == number);

    private static string AssetsPath(ContentItemDetailResponse item, int number) => $"{Items}/{item.Item.Id}/versions/{Version(item, number).Id}/assets";

    private async Task<ContentAssetResponse> UploadAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, int number, byte[] bytes, string name) =>
        await ReadAsync<ContentAssetResponse>(await ContentAssetTestKit.UploadAsync(factory, AssetsPath(item, number), caller, bytes, name), HttpStatusCode.Created);

    private async Task<byte[]> DownloadAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, int number, Guid assetId)
    {
        using var response = await _api.SendAsync(HttpMethod.Get, $"{AssetsPath(item, number)}/{assetId}", caller);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsByteArrayAsync();
    }

    private Task<HttpResponseMessage> CreateVersionRawAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item) =>
        _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions", caller, new CreateContentVersionRequest(Version(item, 1).Id, item.Item.Version));

    private async Task<ContentItemDetailResponse> PublishAsync(TestSessions.SignedIn author, TestSessions.SignedIn reviewer, ContentItemDetailResponse draft)
    {
        var submitted = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post,
            $"{Items}/{draft.Item.Id}/versions/{Version(draft, 1).Id}/submit", author, new ContentVersionActionRequest(Version(draft, 1).Version)));
        return await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post,
            $"{Items}/{draft.Item.Id}/versions/{Version(submitted, 1).Id}/approve-and-publish", reviewer, new ContentVersionActionRequest(Version(submitted, 1).Version)));
    }

    private async Task<(TestSessions.SignedIn Author, TestSessions.SignedIn Reviewer)> TwoAdminsAsync()
    {
        foreach (var code in new[] { Permissions.ContentAuthor, Permissions.ContentReview })
        {
            _api.Db.Execute(
                "INSERT INTO identity.role_permissions (role_id, permission_id) " +
                $"VALUES ('{SystemRoles.AcademicAdminId}', '{Permissions.Catalog.Single(entry => entry.Code == code).Id}') ON CONFLICT DO NOTHING");
        }

        return (await AdminAsync(), await AdminAsync());
    }

    private async Task<TestSessions.SignedIn> AdminAsync()
    {
        var admin = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        var granter = await TestSessions.CreateAsync(factory);
        TestClassAccess.Assign(_api.Db, admin, granter.UserId, [Class6]);
        return admin;
    }

    private async Task<ContentItemDetailResponse> CreateAsync(TestSessions.SignedIn caller)
    {
        var language = _api.Db.Single("SELECT value #>> '{}' FROM platform.settings WHERE key = 'localization.default_language'");
        return await ReadAsync<ContentItemDetailResponse>(
            await _api.SendAsync(HttpMethod.Post, Items, caller, new CreateTextNoteRequest("Class", Class6, [new(language, "Title", "Body")])),
            HttpStatusCode.Created);
    }
}

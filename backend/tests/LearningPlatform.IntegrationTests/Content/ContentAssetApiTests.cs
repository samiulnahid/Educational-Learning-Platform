using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Assets;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Content;

/// <summary>Shared helpers for the OB-61 asset tests: file bodies with real signatures and multipart uploads.</summary>
internal static class ContentAssetTestKit
{
    public static byte[] Pdf(int size) => WithHeader("%PDF-1.7\n"u8, size);

    public static byte[] Png(int size) => WithHeader([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], size);

    public static byte[] Jpeg(int size) => WithHeader([0xFF, 0xD8, 0xFF, 0xE0], size);

    public static byte[] Webp(int size) => WithHeader([.. "RIFF"u8, 0, 0, 0, 0, .. "WEBP"u8], size);

    private static byte[] WithHeader(ReadOnlySpan<byte> header, int size)
    {
        var bytes = new byte[size];
        header[..Math.Min(header.Length, size)].CopyTo(bytes);
        for (var i = header.Length; i < size; i++)
        {
            bytes[i] = (byte)(i * 31);
        }

        return bytes;
    }

    /// <summary>
    /// <c>multipart/form-data</c> with one file part. The part's Content-Type claims an image whatever the bytes are:
    /// the API must ignore it.
    /// </summary>
    public static MultipartFormDataContent Form(byte[] bytes, string fileName, string field = "file")
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return new MultipartFormDataContent { { file, field, fileName } };
    }

    public static Task<HttpResponseMessage> UploadAsync(
        WebApplicationFactory<Program> factory, string path, TestSessions.SignedIn caller, byte[] bytes, string fileName) =>
        SendAsync(factory, HttpMethod.Post, path, caller, Form(bytes, fileName));

    /// <summary>A browser request (Origin and CSRF token added) with any body.</summary>
    public static async Task<HttpResponseMessage> SendAsync(
        WebApplicationFactory<Program> factory, HttpMethod method, string path, TestSessions.SignedIn caller, HttpContent? content, string language = "en")
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(method, path) { Content = content };
        request.Headers.Add("Accept-Language", language);
        request.Headers.Add("Cookie", caller.Cookie);
        return await client.SendAsync(request);
    }

    public static string Sha256Hex(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}

/// <summary>
/// OB-61 end to end through the real API, against a DISPOSABLE database and a private temporary storage directory:
/// upload, list, streamed download and delete of a Draft's files; the file checks (signature against extension, the
/// client's MIME type ignored, empty, the 25 MB boundary, hostile names, malformed multipart); authorization (author
/// only, Draft only, class scope and invisible versions answered as 404, cross-version ids, CSRF); the database rule
/// that files change only on a Draft; and that a refused upload leaves no row, no object and no temporary file.
/// </summary>
public sealed class ContentAssetApiTests(ContentApiFactory factory) : IClassFixture<ContentApiFactory>
{
    private const string Items = "/api/v1/content/items";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    // ---------------------------------------------------------------- round trip

    [Fact]
    public async Task Upload_List_Download_Delete_RoundTrip_StreamsTheExactBytes_AndAudits()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author);
        var assets = AssetsPath(draft);
        var bytes = ContentAssetTestKit.Pdf(200_000);

        var created = await ContentAssetTestKit.UploadAsync(factory, assets, author, bytes, "../../etc/Lesson notes.pdf");
        var location = created.Headers.Location?.OriginalString;
        var asset = await ReadAsync<ContentAssetResponse>(created, HttpStatusCode.Created);
        Assert.EndsWith($"{assets}/{asset.Id}", location, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(("Pdf", "Lesson notes.pdf", 200_000L, ContentAssetTestKit.Sha256Hex(bytes), author.UserId),
            (asset.Kind, asset.FileName, asset.SizeBytes, asset.Sha256, asset.CreatedBy));

        // Stored under the generated key inside the private root; no temporary file is left.
        Assert.Equal($"content-assets/{asset.Id:N}", _api.Db.Single($"SELECT storage_key FROM content.version_assets WHERE id = '{asset.Id}'"));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(ObjectPath(asset.Id)));
        Assert.Empty(TemporaryFiles());

        var list = await ReadAsync<PagedResponse<ContentAssetResponse>>(await _api.SendAsync(HttpMethod.Get, assets, author));
        Assert.Equal(asset.Id, Assert.Single(list.Items).Id);
        Assert.Equal(1, list.TotalCount);

        using (var download = await _api.SendAsync(HttpMethod.Get, $"{assets}/{asset.Id}", author))
        {
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            Assert.Equal(bytes, await download.Content.ReadAsByteArrayAsync());
            Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
            Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal("Lesson notes.pdf", download.Content.Headers.ContentDisposition?.FileNameStar);
            Assert.Equal("nosniff", Assert.Single(download.Headers.GetValues("X-Content-Type-Options")));
            Assert.Contains("sandbox", Assert.Single(download.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
            Assert.True(download.Headers.CacheControl?.NoStore);
        }

        using (var deleted = await _api.SendAsync(HttpMethod.Delete, $"{assets}/{asset.Id}", author))
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        Assert.False(File.Exists(ObjectPath(asset.Id)));
        Assert.Empty((await ReadAsync<PagedResponse<ContentAssetResponse>>(await _api.SendAsync(HttpMethod.Get, assets, author))).Items);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{assets}/{asset.Id}", author), HttpStatusCode.NotFound, ContentErrorCodes.AssetNotFound);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Delete, $"{assets}/{asset.Id}", author), HttpStatusCode.NotFound, ContentErrorCodes.AssetNotFound);

        Assert.Equal(
            [$"{ContentAuditEvents.AssetUploaded} {asset.Id}", $"{ContentAuditEvents.AssetDeleted} {asset.Id}"],
            _api.Db.Column($"SELECT action || ' ' || (changes ->> 'assetId') FROM audit.audit_logs WHERE entity_id = '{Version(draft).Id}' AND action LIKE 'content.asset_%' ORDER BY occurred_at, id"));
    }

    [Fact]
    public async Task Upload_EachAcceptedType_IsDetectedFromItsBytes()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var assets = AssetsPath(await CreateAsync(author));
        foreach (var (bytes, name, kind, mediaType) in new[]
        {
            (ContentAssetTestKit.Png(100), "diagram.PNG", "Png", "image/png"),
            (ContentAssetTestKit.Jpeg(100), "photo.jpg", "Jpeg", "image/jpeg"),
            (ContentAssetTestKit.Jpeg(100), "photo.jpeg", "Jpeg", "image/jpeg"),
            (ContentAssetTestKit.Webp(100), "figure.webp", "Webp", "image/webp"),
        })
        {
            var asset = await ReadAsync<ContentAssetResponse>(await ContentAssetTestKit.UploadAsync(factory, assets, author, bytes, name), HttpStatusCode.Created);
            Assert.Equal(kind, asset.Kind);
            using var download = await _api.SendAsync(HttpMethod.Get, $"{assets}/{asset.Id}", author);
            Assert.Equal(mediaType, download.Content.Headers.ContentType?.MediaType);
            Assert.Equal(bytes, await download.Content.ReadAsByteArrayAsync());
        }
    }

    // ---------------------------------------------------------------- invalid files: nothing is kept

    public static TheoryData<string, string, string> RejectedFiles => new()
    {
        // case, file name, expected code (the bytes are chosen in the test)
        { "png bytes named .pdf", "notes.pdf", ContentErrorCodes.AssetUnsupportedType },
        { "pdf bytes named .png", "image.png", ContentErrorCodes.AssetUnsupportedType },
        { "executable", "setup.exe", ContentErrorCodes.AssetUnsupportedType },
        { "svg (scriptable)", "drawing.svg", ContentErrorCodes.AssetUnsupportedType },
        { "html", "page.html", ContentErrorCodes.AssetUnsupportedType },
        { "no extension", "README", ContentErrorCodes.AssetUnsupportedType },
        { "double extension", "notes.pdf.exe", ContentErrorCodes.AssetUnsupportedType },
        { "only dots", "..", ContentErrorCodes.AssetUnsupportedType },
        { "text named .pdf", "fake.pdf", ContentErrorCodes.AssetUnsupportedType },
        { "empty", "empty.pdf", ContentErrorCodes.AssetInvalidUpload },
    };

    [Theory]
    [MemberData(nameof(RejectedFiles))]
    public async Task Upload_InvalidFile_IsRefused_AndLeavesNothing(string name, string fileName, string code)
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author);
        var bytes = name switch
        {
            "png bytes named .pdf" => ContentAssetTestKit.Png(500),
            "text named .pdf" => Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>"),
            "empty" => [],
            _ => ContentAssetTestKit.Pdf(500),
        };
        var objects = StoredObjects();

        await AssertProblemAsync(await ContentAssetTestKit.UploadAsync(factory, AssetsPath(draft), author, bytes, fileName), HttpStatusCode.BadRequest, code);

        AssertNothingKept(draft, objects);
    }

    [Fact]
    public async Task Upload_SizeBoundary_25MiBIsAccepted_OneByteMoreIsRefused()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author);
        var limit = (int)ContentAssetFiles.MaxSizeBytes;
        Assert.Equal(25 * 1024 * 1024, limit);

        var exact = ContentAssetTestKit.Pdf(limit);
        var asset = await ReadAsync<ContentAssetResponse>(await ContentAssetTestKit.UploadAsync(factory, AssetsPath(draft), author, exact, "exact.pdf"), HttpStatusCode.Created);
        Assert.Equal((long)limit, asset.SizeBytes);
        Assert.Equal(ContentAssetTestKit.Sha256Hex(exact), asset.Sha256);

        var objects = StoredObjects();
        await AssertProblemAsync(
            await ContentAssetTestKit.UploadAsync(factory, AssetsPath(draft), author, ContentAssetTestKit.Pdf(limit + 1), "over.pdf"),
            HttpStatusCode.BadRequest, ContentErrorCodes.AssetTooLarge);
        Assert.Equal(objects, StoredObjects());
        Assert.Empty(TemporaryFiles());
        Assert.Equal("1", _api.Db.Single($"SELECT count(*) FROM content.version_assets WHERE version_id = '{Version(draft).Id}'"));
    }

    [Fact]
    public async Task Upload_MalformedRequests_AreRefused_AndLeaveNothing()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author);
        var objects = StoredObjects();
        var pdf = ContentAssetTestKit.Pdf(100);

        HttpContent[] bodies =
        [
            new StringContent("{\"file\":\"JVBERi0=\"}", Encoding.UTF8, "application/json"),          // not multipart
            new ByteArrayContent(pdf) { Headers = { ContentType = new MediaTypeHeaderValue("application/pdf") } }, // raw body
            ContentAssetTestKit.Form(pdf, "notes.pdf", field: "document"),                             // wrong field name
            new MultipartFormDataContent { { new StringContent("notes"), "file" } },                   // not a file part
            Truncated(pdf),                                                                            // the body ends before the closing boundary
            UnterminatedHeaders(),                                                                     // the part headers never end
            WithBoundary(pdf, new string('b', 71)),                                                    // boundary over 70 characters
        ];

        foreach (var body in bodies)
        {
            await AssertProblemAsync(
                await ContentAssetTestKit.SendAsync(factory, HttpMethod.Post, AssetsPath(draft), author, body),
                HttpStatusCode.BadRequest, ContentErrorCodes.AssetInvalidUpload);
        }

        AssertNothingKept(draft, objects);
    }

    [Fact]
    public async Task Upload_WithoutCsrfToken_IsRefusedBeforeTheBodyIsRead()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author);
        var objects = StoredObjects();

        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, AssetsPath(draft)) { Content = ContentAssetTestKit.Form(ContentAssetTestKit.Pdf(100), "notes.pdf") };
        request.Headers.Add("Origin", TestFrontend.Origin);
        request.Headers.Add("Cookie", author.Cookie);
        await AssertProblemAsync(await client.SendAsync(request), HttpStatusCode.Forbidden, "auth.csrf_invalid");

        AssertNothingKept(draft, objects);
    }

    // ---------------------------------------------------------------- the per-version limit (20)

    [Fact]
    public async Task Limit_TwentyFilesAreAccepted_TheTwentyFirstIsRefused_AndRoomReturnsAfterADelete()
    {
        Assert.Equal(20, ContentAssetFiles.MaxPerVersion);
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author);
        var assets = AssetsPath(draft);
        ContentAssetResponse? first = null;
        for (var i = 0; i < ContentAssetFiles.MaxPerVersion; i++)
        {
            var created = await ReadAsync<ContentAssetResponse>(
                await ContentAssetTestKit.UploadAsync(factory, assets, author, ContentAssetTestKit.Pdf(100 + i), $"f{i}.pdf"), HttpStatusCode.Created);
            first ??= created;
        }

        var objects = StoredObjects();
        var rows = AssetRows();
        var body = await AssertProblemAsync(
            await ContentAssetTestKit.UploadAsync(factory, assets, author, ContentAssetTestKit.Pdf(100), "one-more.pdf"),
            HttpStatusCode.UnprocessableEntity, ContentErrorCodes.AssetLimitReached);
        Assert.Contains("20", body, StringComparison.Ordinal);
        Assert.Equal(objects, StoredObjects());
        Assert.Equal(rows, AssetRows());
        Assert.Empty(TemporaryFiles());

        // Bangla message too.
        using (var bangla = await ContentAssetTestKit.SendAsync(factory, HttpMethod.Post, assets, author, ContentAssetTestKit.Form(ContentAssetTestKit.Pdf(100), "x.pdf"), "bn"))
        {
            var text = await bangla.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.UnprocessableEntity, bangla.StatusCode);
            Assert.Matches("[\u0980-\u09FF]", text);
        }

        using (var deleted = await _api.SendAsync(HttpMethod.Delete, $"{assets}/{first!.Id}", author))
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        }

        await ReadAsync<ContentAssetResponse>(await ContentAssetTestKit.UploadAsync(factory, assets, author, ContentAssetTestKit.Pdf(100), "again.pdf"), HttpStatusCode.Created);
        Assert.Equal("20", _api.Db.Single($"SELECT count(*) FROM content.version_assets WHERE version_id = '{Version(draft).Id}'"));
    }

    [Fact]
    public async Task Limit_ConcurrentUploads_NeverExceedTwenty_AndRefusedOnesLeaveNoObject()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author);
        var assets = AssetsPath(draft);
        for (var i = 0; i < ContentAssetFiles.MaxPerVersion - 2; i++)
        {
            await ReadAsync<ContentAssetResponse>(await ContentAssetTestKit.UploadAsync(factory, assets, author, ContentAssetTestKit.Pdf(100 + i), $"f{i}.pdf"), HttpStatusCode.Created);
        }

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i =>
            ContentAssetTestKit.UploadAsync(factory, assets, author, ContentAssetTestKit.Png(50_000 + i), $"race{i}.png")));
        var statuses = responses.Select(response => response.StatusCode).ToArray();
        foreach (var response in responses)
        {
            response.Dispose();
        }

        Assert.Equal(2, statuses.Count(status => status == HttpStatusCode.Created));
        Assert.Equal(6, statuses.Count(status => status == HttpStatusCode.UnprocessableEntity));
        Assert.Equal("20", _api.Db.Single($"SELECT count(*) FROM content.version_assets WHERE version_id = '{Version(draft).Id}'"));

        // Every stored object has its row (the refused uploads removed theirs).
        Assert.Equal(
            _api.Db.Column("SELECT replace(storage_key, 'content-assets/', '') FROM content.version_assets ORDER BY 1").Order(StringComparer.Ordinal),
            StoredObjects());
        Assert.Empty(TemporaryFiles());
    }

    // ---------------------------------------------------------------- authorization

    [Fact]
    public async Task OtherAuthors_OutOfScopeAdmins_AndUnknownIds_GetNotFound_AndNothingChanges()
    {
        var (author, otherAuthor) = await TwoAdminsAsync(Class6);
        var outOfScope = await AdminAsync(Class9);
        var draft = await CreateAsync(author);
        var assets = AssetsPath(draft);
        var asset = await ReadAsync<ContentAssetResponse>(await ContentAssetTestKit.UploadAsync(factory, assets, author, ContentAssetTestKit.Pdf(100), "a.pdf"), HttpStatusCode.Created);
        var objects = StoredObjects();
        var rows = AssetRows();

        // Another author in the same class cannot see the Draft: every operation answers like a missing version.
        await AssertProblemAsync(await ContentAssetTestKit.UploadAsync(factory, assets, otherAuthor, ContentAssetTestKit.Pdf(100), "b.pdf"), HttpStatusCode.NotFound, ContentErrorCodes.VersionNotFound);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, assets, otherAuthor), HttpStatusCode.NotFound, ContentErrorCodes.VersionNotFound);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{assets}/{asset.Id}", otherAuthor), HttpStatusCode.NotFound, ContentErrorCodes.VersionNotFound);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Delete, $"{assets}/{asset.Id}", otherAuthor), HttpStatusCode.NotFound, ContentErrorCodes.VersionNotFound);

        // Outside the class scope, an existing item and a missing one answer alike (no existence oracle).
        var missingItem = $"{Items}/{Guid.NewGuid()}/versions/{Version(draft).Id}/assets";
        foreach (var path in new[] { assets, missingItem })
        {
            await AssertProblemAsync(await ContentAssetTestKit.UploadAsync(factory, path, outOfScope, ContentAssetTestKit.Pdf(100), "c.pdf"), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, path, outOfScope), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{path}/{asset.Id}", outOfScope), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Delete, $"{path}/{asset.Id}", outOfScope), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        }

        // An asset id of another version (even the caller's own) is not found through this version.
        var otherDraft = await CreateAsync(author);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{AssetsPath(otherDraft)}/{asset.Id}", author), HttpStatusCode.NotFound, ContentErrorCodes.AssetNotFound);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Delete, $"{AssetsPath(otherDraft)}/{asset.Id}", author), HttpStatusCode.NotFound, ContentErrorCodes.AssetNotFound);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{draft.Item.Id}/versions/{Version(otherDraft).Id}/assets/{asset.Id}", author),
            HttpStatusCode.NotFound, ContentErrorCodes.VersionNotFound);

        Assert.Equal(objects, StoredObjects());
        Assert.Equal(rows, AssetRows());
    }

    [Fact]
    public async Task AfterSubmit_TheReviewerReads_ButNobodyChangesTheFiles()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author);
        var assets = AssetsPath(draft);
        var bytes = ContentAssetTestKit.Png(1000);
        var asset = await ReadAsync<ContentAssetResponse>(await ContentAssetTestKit.UploadAsync(factory, assets, author, bytes, "fig.png"), HttpStatusCode.Created);

        // Before submit the reviewer cannot see the Draft.
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, assets, reviewer), HttpStatusCode.NotFound, ContentErrorCodes.VersionNotFound);

        var submitted = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{draft.Item.Id}/versions/{Version(draft).Id}/submit", author,
            new ContentVersionActionRequest(Version(draft).Version)));
        Assert.Equal("Submitted", Version(submitted).State);
        var objects = StoredObjects();
        var rows = AssetRows();

        Assert.Equal(asset.Id, Assert.Single((await ReadAsync<PagedResponse<ContentAssetResponse>>(await _api.SendAsync(HttpMethod.Get, assets, reviewer))).Items).Id);
        using (var download = await _api.SendAsync(HttpMethod.Get, $"{assets}/{asset.Id}", reviewer))
        {
            Assert.Equal(bytes, await download.Content.ReadAsByteArrayAsync());
        }

        await AssertProblemAsync(await ContentAssetTestKit.UploadAsync(factory, assets, author, ContentAssetTestKit.Pdf(100), "late.pdf"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VersionNotEditable);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Delete, $"{assets}/{asset.Id}", author), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VersionNotEditable);
        await AssertProblemAsync(await ContentAssetTestKit.UploadAsync(factory, assets, reviewer, ContentAssetTestKit.Pdf(100), "mine.pdf"), HttpStatusCode.Forbidden, ContentErrorCodes.AuthorOnly);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Delete, $"{assets}/{asset.Id}", reviewer), HttpStatusCode.Forbidden, ContentErrorCodes.AuthorOnly);

        Assert.Equal(objects, StoredObjects());
        Assert.Equal(rows, AssetRows());
        Assert.Empty(TemporaryFiles());
    }

    [Fact]
    public async Task ReviewOnlyAdmin_CannotUploadOrDelete_StaffWithoutContentPermissions_CannotRead()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author);
        var assets = AssetsPath(draft);
        var asset = await ReadAsync<ContentAssetResponse>(await ContentAssetTestKit.UploadAsync(factory, assets, author, ContentAssetTestKit.Pdf(100), "a.pdf"), HttpStatusCode.Created);

        ResetPermissions();
        GrantAcademicAdmin(Permissions.ContentReview);
        await AssertProblemAsync(await ContentAssetTestKit.UploadAsync(factory, assets, author, ContentAssetTestKit.Pdf(100), "b.pdf"), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Delete, $"{assets}/{asset.Id}", author), HttpStatusCode.Forbidden, "auth.forbidden");

        ResetPermissions();
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, assets, author), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{assets}/{asset.Id}", author), HttpStatusCode.Forbidden, "auth.forbidden");
        Assert.Equal("1", _api.Db.Single($"SELECT count(*) FROM content.version_assets WHERE id = '{asset.Id}'"));
    }

    [Fact]
    public async Task List_PageOutOfRange_IsAValidationError()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var assets = AssetsPath(await CreateAsync(author));
        using var zero = await _api.SendAsync(HttpMethod.Get, $"{assets}?page=0", author);
        Assert.Equal(HttpStatusCode.BadRequest, zero.StatusCode);
        using var huge = await _api.SendAsync(HttpMethod.Get, $"{assets}?pageSize=101", author);
        Assert.Equal(HttpStatusCode.BadRequest, huge.StatusCode);
    }

    // ---------------------------------------------------------------- the database rule

    [Fact]
    public async Task Database_FilesChangeOnlyOnADraft_AndARowIsNeverUpdated()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author);
        var asset = await ReadAsync<ContentAssetResponse>(await ContentAssetTestKit.UploadAsync(factory, AssetsPath(draft), author, ContentAssetTestKit.Pdf(100), "a.pdf"), HttpStatusCode.Created);
        Assert.Equal(PostgresErrorCodes.CheckViolation, Fails($"UPDATE content.version_assets SET file_name = 'renamed.pdf' WHERE id = '{asset.Id}'"));

        await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{draft.Item.Id}/versions/{Version(draft).Id}/submit", author,
            new ContentVersionActionRequest(Version(draft).Version)));
        Assert.Equal(PostgresErrorCodes.CheckViolation, Fails($"DELETE FROM content.version_assets WHERE id = '{asset.Id}'"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, Fails(
            "INSERT INTO content.version_assets (id, version_id, kind, file_name, size_bytes, sha256, storage_key, created_by, created_at) " +
            $"VALUES ('{Guid.NewGuid()}', '{Version(draft).Id}', 'Pdf', 'x.pdf', 1, decode(repeat('00', 32), 'hex'), 'content-assets/{Guid.NewGuid():N}', '{author.UserId}', now())"));

        // The table's own checks: key format, size range, digest length, a file name without paths.
        var otherDraft = await CreateAsync(author);
        foreach (var (column, value) in new[]
        {
            ("storage_key", "'../content-assets/x'"), ("size_bytes", "26214401"), ("size_bytes", "0"), ("sha256", "'\\x00'::bytea"), ("file_name", "'a/b.pdf'"), ("kind", "'Svg'"),
        })
        {
            var values = new Dictionary<string, string>
            {
                ["kind"] = "'Pdf'", ["file_name"] = "'x.pdf'", ["size_bytes"] = "1", ["sha256"] = "decode(repeat('00', 32), 'hex')",
                ["storage_key"] = $"'content-assets/{Guid.NewGuid():N}'",
            };
            values[column] = value;
            Assert.Equal(PostgresErrorCodes.CheckViolation, Fails(
                "INSERT INTO content.version_assets (id, version_id, kind, file_name, size_bytes, sha256, storage_key, created_by, created_at) " +
                $"VALUES ('{Guid.NewGuid()}', '{Version(otherDraft).Id}', {values["kind"]}, {values["file_name"]}, {values["size_bytes"]}, {values["sha256"]}, {values["storage_key"]}, '{author.UserId}', now())"));
        }
    }

    // ---------------------------------------------------------------- helpers

    private string AssetsPath(ContentItemDetailResponse item) => $"{Items}/{item.Item.Id}/versions/{Version(item).Id}/assets";

    private static ContentVersionResponse Version(ContentItemDetailResponse item) => item.Versions.Single(version => version.Number == 1);

    private string ObjectPath(Guid assetId) => Path.Combine(factory.StorageRoot, "content-assets", assetId.ToString("N"));

    private string[] StoredObjects()
    {
        var directory = Path.Combine(factory.StorageRoot, "content-assets");
        return Directory.Exists(directory) ? [.. Directory.GetFiles(directory).Select(Path.GetFileName).Order(StringComparer.Ordinal)!] : [];
    }

    private string[] TemporaryFiles()
    {
        var directory = Path.Combine(factory.StorageRoot, ".tmp");
        return Directory.Exists(directory) ? Directory.GetFiles(directory) : [];
    }

    private string AssetRows() => _api.Db.Single("SELECT count(*)::text || '#' || coalesce(string_agg(id::text, ',' ORDER BY id), '') FROM content.version_assets");

    private void AssertNothingKept(ContentItemDetailResponse draft, string[] objectsBefore)
    {
        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM content.version_assets WHERE version_id = '{Version(draft).Id}'"));
        Assert.Equal(objectsBefore, StoredObjects());
        Assert.Empty(TemporaryFiles());
        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE entity_id = '{Version(draft).Id}' AND action LIKE 'content.asset_%'"));
    }

    private string? Fails(string sql)
    {
        try
        {
            _api.Db.Execute(sql);
            return null;
        }
        catch (PostgresException exception)
        {
            return exception.SqlState;
        }
    }

    /// <summary>A file part whose body never reaches the closing boundary (the upload ends early).</summary>
    private static MultipartContent Truncated(byte[] bytes) =>
        Raw([.. "--xyz\r\nContent-Disposition: form-data; name=\"file\"; filename=\"t.pdf\"\r\n\r\n"u8, .. bytes], "xyz");

    /// <summary>Part headers that never end.</summary>
    private static MultipartContent UnterminatedHeaders() =>
        Raw([.. "--xyz\r\nContent-Disposition: form-data; name=\"file\"; filename=\"t.pdf\"\r\n"u8], "xyz");

    private static MultipartContent WithBoundary(byte[] bytes, string boundary) =>
        Raw([.. Encoding.ASCII.GetBytes($"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"t.pdf\"\r\n\r\n"), .. bytes,
            .. Encoding.ASCII.GetBytes($"\r\n--{boundary}--\r\n")], boundary);

    private static MultipartContent Raw(byte[] body, string boundary)
    {
        var raw = new ByteArrayContent(body);
        raw.Headers.ContentType = MediaTypeHeaderValue.Parse($"multipart/form-data; boundary={boundary}");
        return new RawMultipart(raw);
    }

    /// <summary>Hand-written multipart bytes sent as they are (HttpClient's own multipart content is always well formed).</summary>
    private sealed class RawMultipart : MultipartContent
    {
        private readonly HttpContent _raw;

        public RawMultipart(HttpContent raw)
        {
            _raw = raw;
            Headers.ContentType = raw.Headers.ContentType;
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => _raw.CopyToAsync(stream);

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken) =>
            _raw.CopyToAsync(stream, cancellationToken);

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }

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

/// <summary>No <c>FileStorage</c> configured: the asset endpoints fail closed with 503 and keep nothing; the rest of the API works.</summary>
public sealed class ContentAssetStorageUnavailableTests(ContainersApiFactory factory) : IClassFixture<ContainersApiFactory>
{
    [Fact]
    public async Task Upload_WithoutConfiguredStorage_Is503_AndKeepsNothing()
    {
        var api = new AcademicTestClient(factory, factory.PostgresConnectionString);
        var superAdmin = await TestSessions.CreateAsync(factory);
        var language = api.Db.Single("SELECT value #>> '{}' FROM platform.settings WHERE key = 'localization.default_language'");
        var draft = await ReadAsync<ContentItemDetailResponse>(await api.SendAsync(HttpMethod.Post, "/api/v1/content/items", superAdmin,
            new CreateTextNoteRequest("Class", AcademicReferenceData.ClassId(6), [new(language, "Title", "Body")])), HttpStatusCode.Created);
        var assets = $"/api/v1/content/items/{draft.Item.Id}/versions/{draft.Versions[0].Id}/assets";

        var body = await AssertProblemAsync(
            await ContentAssetTestKit.UploadAsync(factory, assets, superAdmin, ContentAssetTestKit.Pdf(100), "a.pdf"),
            HttpStatusCode.ServiceUnavailable, ContentErrorCodes.AssetStorageUnavailable);
        Assert.DoesNotContain("not configured", body, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("0", api.Db.Single("SELECT count(*) FROM content.version_assets"));
        Assert.Equal("0", api.Db.Single("SELECT count(*) FROM audit.audit_logs WHERE action LIKE 'content.asset_%'"));

        // Listing reads only the database and still works.
        Assert.Empty((await ReadAsync<PagedResponse<ContentAssetResponse>>(await api.SendAsync(HttpMethod.Get, assets, superAdmin))).Items);
    }
}

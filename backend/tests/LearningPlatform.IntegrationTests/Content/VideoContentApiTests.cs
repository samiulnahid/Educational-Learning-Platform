using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Subscription;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Video;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Serilog.Core;
using Serilog.Events;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Content;

/// <summary>
/// Own container with the fake video provider (Testing environment only), processing that finishes at once, an 8 MiB size
/// limit (above Cloudflare's 5 MiB smallest chunk, so a resumed two-chunk upload fits; a larger declared size is refused
/// at reservation, with no body), an adjustable clock (the A11 grace), the test entitlement double and (L3.2b-1) the
/// approved Student playback limits.
/// </summary>
public sealed class VideoApiFactory : ContainersApiFactory
{
    public const long MaxBytes = 8L * 1024 * 1024;
    public const int MaxDurationSeconds = 900;

    public TestEntitlements Entitlements { get; } = new();

    public TestTimeProvider Clock { get; } = new();

    /// <summary>Every Serilog event of the host at the configured levels (the API reads sinks from the services).</summary>
    public VideoLogEvents Logs { get; } = new();

    public FakeVideoProvider Provider => (FakeVideoProvider)Services.GetRequiredService<IVideoProvider>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Video:Provider", VideoOptions.FakeProvider);
        builder.UseSetting("Video:MaxUploadBytes", MaxBytes.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("Video:MaxDurationSeconds", MaxDurationSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("Video:Fake:ProcessingSeconds", "0");
        builder.UseSetting("Video:Fake:DurationSeconds", "600");
        // L3.2b-1: the approved playback limits (5 per Student and lesson, 20 per Student), with an hour-long window so a
        // minute boundary can never fall inside a limit test; the minute itself is the production default.
        builder.UseSetting("RateLimiting:VideoPlaybackPerVideo:PermitLimit", "5");
        builder.UseSetting("RateLimiting:VideoPlaybackPerVideo:WindowSeconds", "3600");
        builder.UseSetting("RateLimiting:VideoPlaybackPerStudent:PermitLimit", "20");
        builder.UseSetting("RateLimiting:VideoPlaybackPerStudent:WindowSeconds", "3600");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISubscriptionEntitlements>();
            services.AddSingleton<ISubscriptionEntitlements>(Entitlements);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<ILogEventSink>(Logs);
            services.Configure<MvcOptions>(options => options.Filters.Add(FailingUploads));
        });
    }

    /// <summary>Throws in the fake upload action for requests that ask for it (the unhandled-exception path, review F1).</summary>
    public FailingFakeUploadFilter FailingUploads { get; } = new();
}

/// <summary>
/// After routing, authentication, the permission and CSRF checks, just before the fake upload action runs: for a request
/// with the <see cref="Header"/> header, records the token the action would receive and throws an unhandled exception,
/// so the request goes through the real exception handler (<c>UseExceptionHandler</c>, <c>GlobalExceptionHandler</c>).
/// </summary>
public sealed class FailingFakeUploadFilter : IActionFilter
{
    public const string Header = "X-Test-Fail-Upload";

    private readonly ConcurrentQueue<string> _tokens = new();

    public IReadOnlyList<string> Tokens => [.. _tokens];

    public void OnActionExecuting(ActionExecutingContext context)
    {
        if (context.HttpContext.Request.Headers.ContainsKey(Header)
            && context.ActionArguments.TryGetValue("token", out var token) && token is string value)
        {
            _tokens.Enqueue(value);
            throw new InvalidOperationException("Test failure in the fake upload action.");
        }
    }

    public void OnActionExecuted(ActionExecutedContext context)
    {
    }
}

/// <summary>
/// The API's <c>AddSerilog</c> (without <c>preserveStaticLogger</c>) points the process-wide <c>Log.Logger</c>, which every
/// host's logger factory writes to, at the host built last. So the tests that read <see cref="VideoLogEvents"/> never run
/// in parallel with another host: in this collection the video host is the one built last while they run. Production
/// runs one API host per process.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class VideoLogCapture
{
    public const string Name = "Video log capture (L3.1)";
}

/// <summary>Each log event as text: the rendered message, every property and the exception.</summary>
public sealed class VideoLogEvents : ILogEventSink
{
    private readonly ConcurrentQueue<string> _events = new();

    public IReadOnlyList<string> All => [.. _events];

    public void Emit(LogEvent logEvent) =>
        _events.Enqueue(string.Join(
            " | ",
            [
                logEvent.RenderMessage(CultureInfo.InvariantCulture),
                .. logEvent.Properties.Select(property => $"{property.Key}={property.Value}"),
                logEvent.Exception?.ToString() ?? string.Empty,
            ]));
}

/// <summary>
/// L3.1 (owner decisions D1–D3, 2026-12-18) through the real API against a DISPOSABLE database, with the fake provider:
/// video lessons only on a Topic or Subtopic (API and database); the upload workflow (reserve → upload → refresh →
/// Ready) with its audit; L3.2a's resumable (tus) fake upload, the declared size and the A11 grace for a lost upload; submit, approve and publish refused until the video is Ready (API and database); the author,
/// token, type and class-scope rules; concurrent and stale reservations; provider failures failing closed; the size and
/// duration limits; a new version carrying the video; removal; the database's reservation and link rules; the
/// idempotent status function; L3.2b-1 Student video lessons and playback (entitlement only, never a preview, the
/// published version's Ready video, the limits, the audit); and that the fake upload token never reaches a
/// log (hence <see cref="VideoLogCapture"/>).
/// </summary>
[Collection(VideoLogCapture.Name)]
public sealed class VideoContentApiTests(VideoApiFactory factory) : IClassFixture<VideoApiFactory>, IDisposable
{
    private const string Items = "/api/v1/content/items";
    private const string Videos = "/api/v1/content/videos";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    private string DefaultLanguage => _api.Db.Single("SELECT value #>> '{}' FROM platform.settings WHERE key = 'localization.default_language'");

    public void Dispose() => factory.Clock.Reset();

    // ---------------------------------------------------------------- anchors (D2)

    [Fact]
    public async Task Create_OnlyOnATopicOrSubtopic_InTheApiAndTheDatabase()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var anchors = Anchors(Class6);
        foreach (var (kind, id) in new[] { ("Class", Class6), ("Subject", anchors.Subject), ("Chapter", anchors.Chapter) })
        {
            await AssertProblemAsync(await CreateRawAsync(author, kind, id, "Not here"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VideoAnchorNotAllowed);
        }

        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM content.items WHERE content_type = 'Video' AND class_id = '{Class6}' AND anchor_kind NOT IN ('Topic', 'Subtopic')"));

        var onTopic = await CreateAsync(author, "Topic", anchors.Topic, "On a topic");
        var onSubtopic = await CreateAsync(author, "Subtopic", anchors.Subtopic, "On a subtopic");
        Assert.Equal(("Video", "Topic", "Video", "Subtopic"), (onTopic.Item.ContentType, onTopic.Item.AnchorKind, onSubtopic.Item.ContentType, onSubtopic.Item.AnchorKind));
        Assert.Null(Version(onTopic, 1).Video);
        Assert.Equal("content.item_created", Audit(onTopic.Item.Id, "action"));

        // The database refuses a video item on any other anchor, whatever writes it.
        var refused = Assert.Throws<PostgresException>(() => _api.Db.Execute(
            "INSERT INTO content.items (id, class_id, anchor_kind, subject_id, chapter_id, topic_id, subtopic_id, content_type, status, created_by, created_at) " +
            $"VALUES ('{Guid.NewGuid()}', '{Class6}', 'Subject', '{anchors.Subject}', NULL, NULL, NULL, 'Video', 'Active', '{author.UserId}', now())"));
        Assert.Equal(("23514", "ck_items_video_anchor"), (refused.SqlState, refused.ConstraintName));

        // Another class's anchor is outside the caller's scope: 404, as for every content item.
        await AssertProblemAsync(await CreateRawAsync(author, "Topic", Anchors(Class9).Topic, "Other class"), HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
    }

    // ---------------------------------------------------------------- the workflow

    [Fact]
    public async Task Workflow_ReserveUploadRefreshReady_ThenSubmitPreviewPublish_IsAuditedAndNeverExposesTheProviderId()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author, "Topic", Anchors(Class6).Topic, "Photosynthesis");

        // Without a ready video nothing is submitted.
        await AssertProblemAsync(await ActRawAsync(author, draft, Version(draft, 1), "submit"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VideoNotReady);

        using var reservedResponse = await ReserveRawAsync(author, draft, Version(draft, 1), size: 4_096);
        Assert.Equal("no-store", reservedResponse.Headers.CacheControl?.ToString());
        var json = await reservedResponse.Content.ReadAsStringAsync();
        var reserved = await ReadAsync<ContentVideoUploadResponse>(reservedResponse);
        var providerId = factory.Provider.ProviderIdOf(reserved.Video.Id)!;
        Assert.DoesNotContain(providerId, json, StringComparison.Ordinal);
        Assert.StartsWith(FakeVideoProvider.UploadPath, reserved.UploadUrl, StringComparison.Ordinal);
        Assert.Equal(("AwaitingUpload", VideoApiFactory.MaxBytes, VideoApiFactory.MaxDurationSeconds), (reserved.Video.Status, reserved.Video.MaxBytes, reserved.Video.MaxDurationSeconds));
        Assert.Equal(reserved.UploadExpiresAt, reserved.Video.UploadExpiresAt);

        // The Draft now shows the video; its token moved.
        var withVideo = await GetAsync(author, draft.Item.Id);
        Assert.Equal(reserved.Video.Id, Version(withVideo, 1).Video!.Id);
        Assert.NotEqual(Version(draft, 1).Version, Version(withVideo, 1).Version);
        Assert.Equal(reserved.Video.Id.ToString(), AuditOf(Version(draft, 1).Id, "content.video_upload_reserved", "changes->>'videoId'"));

        // Still uploading: not submittable, and no preview.
        await AssertProblemAsync(await ActRawAsync(author, withVideo, Version(withVideo, 1), "submit"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VideoNotReady);
        await AssertProblemAsync(await PreviewRawAsync(author, draft), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VideoNotReady);

        // The upload (the fake provider's address) and the status refresh.
        using (var upload = await UploadAsync(author, reserved.UploadUrl, 4_096))
        {
            Assert.Equal(HttpStatusCode.NoContent, upload.StatusCode);
        }

        using (var again = await UploadAsync(author, reserved.UploadUrl, 4_096))
        {
            // The address is one-time.
            await AssertProblemAsync(again, HttpStatusCode.NotFound, ContentErrorCodes.VideoNotFound);
        }

        var ready = await RefreshAsync(author, draft);
        Assert.Equal(("Ready", 4_096L, 600), (ready.Status, ready.SizeBytes, ready.DurationSeconds));
        Assert.NotNull(ready.ReadyAt);
        Assert.Null(ready.UploadExpiresAt);
        Assert.Equal("AwaitingUpload|Ready", AuditOf(Version(draft, 1).Id, "content.video_status_changed", "(changes->>'from') || '|' || (changes->>'to')"));

        // A repeated refresh changes and audits nothing.
        Assert.Equal("Ready", (await RefreshAsync(author, draft)).Status);
        Assert.Equal("1", _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE entity_id = '{Version(draft, 1).Id}' AND action = 'content.video_status_changed'"));

        // Submit; the reviewer previews what was submitted and publishes it.
        var submitted = await ActAsync(author, await GetAsync(author, draft.Item.Id), null, "submit");
        var preview = await ReadAsync<ContentVideoPreviewResponse>(await PreviewRawAsync(reviewer, draft));
        Assert.Equal(FakeVideoProvider.Name, preview.Provider);
        Assert.DoesNotContain(providerId, preview.Url, StringComparison.Ordinal);
        var published = await ActAsync(reviewer, submitted, null, "approve-and-publish");
        Assert.Equal("Published", Version(published, 1).State);
        Assert.Equal("Ready", Version(published, 1).Video!.Status);

        // A submitted or published version's video is never removed or replaced.
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Delete, $"{VersionPath(draft, Version(draft, 1))}/video", author),
            HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VersionNotEditable);
        await AssertProblemAsync(await ReserveRawAsync(author, published, Version(published, 1)), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VersionNotEditable);
    }

    [Fact]
    public async Task Reserve_AuthorTokenTypeAndScopeRules()
    {
        var (author, other) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author, "Topic", Anchors(Class6).Topic, "Rules");

        // Another author cannot even see the Draft: 404; an old token: 409; outside the class scope: 404; another type: 422.
        await AssertProblemAsync(await ReserveRawAsync(other, draft, Version(draft, 1)), HttpStatusCode.NotFound, ContentErrorCodes.VersionNotFound);
        await AssertProblemAsync(await SendAsync(author, $"{VersionPath(draft, Version(draft, 1))}/upload", new ReserveVideoUploadRequest("1", 2_048)),
            HttpStatusCode.Conflict, ContentErrorCodes.VersionConflict);
        var outsider = await AdminAsync(Class9);
        await AssertProblemAsync(await ReserveRawAsync(outsider, draft, Version(draft, 1)), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        await AssertProblemAsync(await RefreshRawAsync(outsider, draft), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        var note = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, Items, author,
            new CreateTextNoteRequest("Topic", Anchors(Class6).Topic, [new(DefaultLanguage, "A note", "Body")])), HttpStatusCode.Created);
        await AssertProblemAsync(await ReserveRawAsync(author, note, Version(note, 1)), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.WrongContentType);

        // Without content.author: writes are refused before the handler; reads (refresh) need any content permission.
        ResetPermissions();
        GrantAcademicAdmin(Permissions.ContentReview);
        await AssertProblemAsync(await ReserveRawAsync(author, draft, Version(draft, 1)), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await RefreshRawAsync(author, draft), HttpStatusCode.NotFound, ContentErrorCodes.VideoNotFound);
        ResetPermissions();
        await AssertProblemAsync(await RefreshRawAsync(author, draft), HttpStatusCode.Forbidden, "auth.forbidden");

        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM content.videos WHERE item_id = '{draft.Item.Id}'"));
    }

    [Fact]
    public async Task Reserve_ConcurrentRequests_OneWins_AStaleReservationIsAbandoned_AndANewUploadReplacesTheLink()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author, "Topic", Anchors(Class6).Topic, "Concurrent");

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ReserveRawAsync(author, draft, Version(draft, 1))));
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        Assert.All(responses.Where(response => response.StatusCode != HttpStatusCode.OK),
            response => Assert.Equal(HttpStatusCode.Conflict, response.StatusCode));
        foreach (var response in responses)
        {
            response.Dispose();
        }

        Assert.Equal("1", _api.Db.Single($"SELECT count(*) FROM content.version_videos WHERE version_id = '{Version(draft, 1).Id}'"));
        var first = Version(await GetAsync(author, draft.Item.Id), 1).Video!.Id;

        // A reservation that never came back (older than the grace period) does not block the next request: abandoned.
        var stale = Guid.NewGuid();
        _api.Db.Execute(
            "INSERT INTO content.videos (id, item_id, version_id, class_id, status, max_bytes, max_duration_seconds, created_by, created_at, status_changed_at) " +
            $"VALUES ('{stale}', '{draft.Item.Id}', '{Version(draft, 1).Id}', '{Class6}', 'Reserved', 1048576, 900, '{author.UserId}', now() - interval '10 minutes', now() - interval '10 minutes')");
        var current = await GetAsync(author, draft.Item.Id);
        var second = await ReadAsync<ContentVideoUploadResponse>(await ReserveRawAsync(author, current, Version(current, 1)));
        Assert.Equal("Abandoned|NotAttached", _api.Db.Single($"SELECT status || '|' || failure_code FROM content.videos WHERE id = '{stale}'"));

        // The new video replaced the link; the earlier one is kept (for the provider clean-up), unlinked.
        Assert.Equal(second.Video.Id, Version(await GetAsync(author, draft.Item.Id), 1).Video!.Id);
        Assert.Equal("AwaitingUpload", _api.Db.Single($"SELECT status FROM content.videos WHERE id = '{first}'"));
        Assert.Equal(first.ToString(), AuditOf(Version(draft, 1).Id, "content.video_upload_reserved", "changes->>'replacedVideoId'", latest: true));
    }

    [Fact]
    public async Task ProviderFailures_FailClosed_AndLeaveNoAttachedVideo()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author, "Topic", Anchors(Class6).Topic, "Unavailable");
        factory.Provider.Unavailable = true;
        try
        {
            await AssertProblemAsync(await ReserveRawAsync(author, draft, Version(draft, 1)), HttpStatusCode.ServiceUnavailable, ContentErrorCodes.VideoProviderUnavailable);
            Assert.Equal("Abandoned|NotAttached|", _api.Db.Single(
                $"SELECT status || '|' || failure_code || '|' || coalesce(provider_video_id, '') FROM content.videos WHERE item_id = '{draft.Item.Id}'"));
            Assert.Null(Version(await GetAsync(author, draft.Item.Id), 1).Video);
        }
        finally
        {
            factory.Provider.Unavailable = false;
        }

        // A video the provider has lost is failed on refresh, and refresh while the provider is down is 503.
        var reserved = await ReserveAsync(author, draft.Item.Id);
        factory.Provider.Unavailable = true;
        try
        {
            await AssertProblemAsync(await RefreshRawAsync(author, draft), HttpStatusCode.ServiceUnavailable, ContentErrorCodes.VideoProviderUnavailable);
        }
        finally
        {
            factory.Provider.Unavailable = false;
        }

        // Decision A11: a video the provider does not report is Missing only once its upload address expired 15 minutes
        // ago (an upload that just finished may not be visible yet); before that nothing changes.
        factory.Provider.Report(reserved.Video.Id, VideoProviderState.Missing);
        Assert.Equal(("AwaitingUpload", (string?)null), Pair(await RefreshAsync(author, draft)));
        factory.Clock.Advance(reserved.UploadExpiresAt - factory.Clock.GetUtcNow() + ContentVideoHandlers.MissingGrace - TimeSpan.FromMinutes(1));
        var later = await TestSessions.AddSessionAsync(factory, author.UserId, author.Role); // the first session's access token has expired
        Assert.Equal(("AwaitingUpload", (string?)null), Pair(await RefreshAsync(later, draft)));
        factory.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(("Failed", "Missing"), Pair(await RefreshAsync(later, draft)));
        await AssertProblemAsync(await ActRawAsync(later, await GetAsync(later, draft.Item.Id), null, "submit"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VideoNotReady);
    }

    [Fact]
    public async Task Limits_ALargerDeclaredSizeIsRefusedAtReservation_AndTooLongFailsTheVideo()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var large = await CreateAsync(author, "Topic", Anchors(Class6).Topic, "Too large");

        // L3.2a: the declared size is checked before the provider is asked; nothing is reserved.
        await AssertProblemAsync(await ReserveRawAsync(author, large, Version(large, 1), size: VideoApiFactory.MaxBytes + 1),
            HttpStatusCode.BadRequest, ContentErrorCodes.VideoTooLarge);
        foreach (var size in new[] { 0L, -1L })
        {
            await AssertProblemAsync(await ReserveRawAsync(author, large, Version(large, 1), size: size), HttpStatusCode.BadRequest, "validation.failed");
        }

        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM content.videos WHERE item_id = '{large.Item.Id}'"));

        // Exactly the limit is accepted, and the upload address takes exactly that many bytes.
        var reserved = await ReserveAsync(author, large.Item.Id, size: VideoApiFactory.MaxBytes);
        Assert.Equal(VideoApiFactory.MaxBytes, await OffsetAsync(author, reserved.UploadUrl, length: true));

        var longer = await CreateAsync(author, "Subtopic", Anchors(Class6).Subtopic, "Too long");
        var second = await ReserveAsync(author, longer.Item.Id);
        factory.Provider.Report(second.Video.Id, VideoProviderState.Ready, 1_000, VideoApiFactory.MaxDurationSeconds + 1);
        Assert.Equal(("Failed", "TooLong"), Pair(await RefreshAsync(author, longer)));
        await AssertProblemAsync(await ActRawAsync(author, await GetAsync(author, longer.Item.Id), null, "submit"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VideoNotReady);
    }

    /// <summary>
    /// The provider reports a failed video (Cloudflare's <c>error</c> state): the status refresh fails it with
    /// <c>ProviderError</c> and writes exactly one audit row; a repeated report changes nothing; it is neither
    /// submittable nor previewable. Covered with the fake provider only (no Cloudflare call).
    /// </summary>
    [Fact]
    public async Task Refresh_AFailureReportedByTheProvider_FailsTheVideoWithProviderError_AuditedOnce()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author, "Topic", Anchors(Class6).Topic, "Provider error");
        var reserved = await ReserveAsync(author, draft.Item.Id);

        factory.Provider.Report(reserved.Video.Id, VideoProviderState.Failed);
        Assert.Equal(("Failed", "ProviderError"), Pair(await RefreshAsync(author, draft)));
        Assert.Equal(("Failed", "ProviderError"), Pair(await RefreshAsync(author, draft)));

        var version = Version(draft, 1).Id;
        Assert.Equal("1", _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE entity_id = '{version}' AND action = 'content.video_status_changed'"));
        Assert.Equal($"{reserved.Video.Id}|AwaitingUpload|Failed|ProviderError", AuditOf(version, "content.video_status_changed",
            "(changes->>'videoId') || '|' || (changes->>'from') || '|' || (changes->>'to') || '|' || (changes->>'failureCode')"));
        await AssertProblemAsync(await PreviewRawAsync(author, draft), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VideoNotReady);
        await AssertProblemAsync(await ActRawAsync(author, await GetAsync(author, draft.Item.Id), null, "submit"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VideoNotReady);
    }

    // ---------------------------------------------------------------- the fake provider's resumable upload (L3.2a, A1)

    [Fact]
    public async Task FakeTusUpload_ResumesFromTheServerOffset_UnderCloudflaresChunkRules()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author, "Topic", Anchors(Class6).Topic, "Resumable");
        const long FirstChunk = FakeVideoProvider.MinChunkBytes; // 5 MiB, a multiple of 256 KiB
        const long Size = FirstChunk + 1_000;
        var reserved = await ReserveAsync(author, draft.Item.Id, size: Size);
        Assert.Equal((0L, Size), (await OffsetAsync(author, reserved.UploadUrl), await OffsetAsync(author, reserved.UploadUrl, length: true)));

        // The tus headers and content type are required.
        foreach (var (content, headers) in new (HttpContent, (string, string?)[])[]
                 {
                     (Chunk(FirstChunk), [("Tus-Resumable", null)]),
                     (Chunk(FirstChunk), [("Tus-Resumable", "0.2.2")]),
                     (Chunk(FirstChunk), [("Upload-Offset", null)]),
                     (Chunk(FirstChunk), [("Upload-Offset", "-1")]),
                     (Chunk(FirstChunk), [("Upload-Offset", "zero")]),
                     (Chunk(FirstChunk, "application/octet-stream"), []),
                 })
        {
            await AssertProblemAsync(await PatchAsync(author, reserved.UploadUrl, 0, content, headers), HttpStatusCode.BadRequest, ContentErrorCodes.VideoInvalidUploadChunk);
        }

        // A non-final chunk below 5 MiB or not a multiple of 256 KiB is refused, and nothing is counted.
        foreach (var size in new[] { FirstChunk - 262_144, FirstChunk + 1 })
        {
            await AssertProblemAsync(await PatchAsync(author, reserved.UploadUrl, 0, Chunk(size)), HttpStatusCode.BadRequest, ContentErrorCodes.VideoInvalidUploadChunk);
        }

        Assert.Equal(0, await OffsetAsync(author, reserved.UploadUrl));

        // The first chunk; then a client that lost track resumes from the server's offset.
        using (var first = await PatchAsync(author, reserved.UploadUrl, 0, Chunk(FirstChunk)))
        {
            Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
            Assert.Equal(FirstChunk.ToString(CultureInfo.InvariantCulture), first.Headers.GetValues("Upload-Offset").Single());
            Assert.Equal("no-store", first.Headers.CacheControl?.ToString());
        }

        Assert.Equal(FirstChunk, await OffsetAsync(author, reserved.UploadUrl));
        await AssertProblemAsync(await PatchAsync(author, reserved.UploadUrl, 0, Chunk(FirstChunk)), HttpStatusCode.Conflict, ContentErrorCodes.VideoUploadOffsetMismatch);
        await AssertProblemAsync(await PatchAsync(author, reserved.UploadUrl, FirstChunk + 1, Chunk(999)), HttpStatusCode.Conflict, ContentErrorCodes.VideoUploadOffsetMismatch);
        Assert.Equal("AwaitingUpload", (await RefreshAsync(author, draft)).Status);

        // More than the declared length is refused; the exact rest completes the upload.
        await AssertProblemAsync(await PatchAsync(author, reserved.UploadUrl, FirstChunk, Chunk(1_001)), HttpStatusCode.BadRequest, ContentErrorCodes.VideoInvalidUploadChunk);
        Assert.Equal(FirstChunk, await OffsetAsync(author, reserved.UploadUrl));
        using (var last = await PatchAsync(author, reserved.UploadUrl, FirstChunk, Chunk(1_000)))
        {
            Assert.Equal(HttpStatusCode.NoContent, last.StatusCode);
            Assert.Equal(Size.ToString(CultureInfo.InvariantCulture), last.Headers.GetValues("Upload-Offset").Single());
        }

        // The address is spent: HEAD and PATCH are 404; the video is ready with the uploaded size.
        using (var head = await ContentAssetTestKit.SendAsync(factory, HttpMethod.Head, reserved.UploadUrl, author, null))
        {
            Assert.Equal(HttpStatusCode.NotFound, head.StatusCode);
        }

        await AssertProblemAsync(await PatchAsync(author, reserved.UploadUrl, Size, Chunk(1)), HttpStatusCode.NotFound, ContentErrorCodes.VideoNotFound);
        var ready = await RefreshAsync(author, draft);
        Assert.Equal(("Ready", Size), (ready.Status, ready.SizeBytes!.Value));
    }

    [Fact]
    public async Task FakeTusUpload_TheTokenIsTheCredentialWithContentAuthor_AndAnExpiredAddressIsGone()
    {
        var (author, other) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author, "Topic", Anchors(Class6).Topic, "Expiring");
        var reserved = await ReserveAsync(author, draft.Item.Id);

        // The token is the credential (like Cloudflare's one-time address); the session still needs content.author.
        ResetPermissions();
        GrantAcademicAdmin(Permissions.ContentReview);
        await AssertProblemAsync(await UploadAsync(author, reserved.UploadUrl, (int)DefaultSize), HttpStatusCode.Forbidden, "auth.forbidden");
        GrantAcademicAdmin(Permissions.ContentAuthor);
        Assert.Equal(0, await OffsetAsync(other, reserved.UploadUrl));

        factory.Clock.Advance(reserved.UploadExpiresAt - factory.Clock.GetUtcNow() + TimeSpan.FromSeconds(1));
        var later = await TestSessions.AddSessionAsync(factory, author.UserId, author.Role);
        await AssertProblemAsync(await UploadAsync(later, reserved.UploadUrl, (int)DefaultSize), HttpStatusCode.NotFound, ContentErrorCodes.VideoNotFound);
        Assert.Equal("AwaitingUpload", (await RefreshAsync(later, draft)).Status);
    }

    [Fact]
    public async Task NewVersion_CarriesTheReadyVideo_RemoveUnlinksIt_AndRestoreNeedsNothingNew()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var published = await PublishedVideoAsync(author, reviewer, Anchors(Class6).Topic, "Versioned");
        var video = Version(published, 1).Video!.Id;

        var withDraft = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{published.Item.Id}/versions", author,
            new CreateContentVersionRequest(Version(published, 1).Id, published.Item.Version)), HttpStatusCode.Created);
        Assert.Equal((video, "Ready"), (Version(withDraft, 2).Video!.Id, Version(withDraft, 2).Video!.Status));

        // Saving the title keeps the video; removing it unlinks it (audited) and the Draft cannot be submitted.
        var saved = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Put, $"{Videos}/{published.Item.Id}/versions/{Version(withDraft, 2).Id}", author,
            new SaveVideoDraftRequest(Version(withDraft, 2).Version, [new(DefaultLanguage, "Versioned, second", "New description")])));
        Assert.Equal(video, Version(saved, 2).Video!.Id);
        using (var removed = await _api.SendAsync(HttpMethod.Delete, $"{VersionPath(saved, Version(saved, 2))}/video", author))
        {
            Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        }

        var unlinked = await GetAsync(author, published.Item.Id);
        Assert.Null(Version(unlinked, 2).Video);
        Assert.Equal(video, Version(unlinked, 1).Video!.Id);
        Assert.Equal(video.ToString(), AuditOf(Version(withDraft, 2).Id, "content.video_removed", "changes->>'videoId'"));
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Delete, $"{VersionPath(saved, Version(saved, 2))}/video", author),
            HttpStatusCode.NotFound, ContentErrorCodes.VideoNotFound);
        await AssertProblemAsync(await ActRawAsync(author, unlinked, Version(unlinked, 2), "submit"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VideoNotReady);
    }

    // ---------------------------------------------------------------- database rules

    [Fact]
    public async Task Database_RefusesSubmitWithoutAReadyVideo_AndKeepsReservationsAndLinksConsistent()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author, "Topic", Anchors(Class6).Topic, "Database");
        var versionId = Version(draft, 1).Id;
        var reserved = await ReserveAsync(author, draft.Item.Id);
        var language = DefaultLanguage;

        var submit = $"UPDATE content.versions SET state = 'Submitted', submitted_at = now(), required_language_code = '{language}' WHERE id = '{versionId}'";
        Assert.Contains("ready video", Refused(submit).MessageText, StringComparison.Ordinal);

        // Status changes only along the machine; rows are never deleted; the provider id is written once.
        Assert.Equal("23514", Refused($"UPDATE content.videos SET status = 'Reserved', provider_video_id = NULL WHERE id = '{reserved.Video.Id}'").SqlState);
        Assert.Equal("23514", Refused($"UPDATE content.videos SET provider_video_id = 'other' WHERE id = '{reserved.Video.Id}'").SqlState);
        Assert.Equal("23514", Refused($"UPDATE content.videos SET max_bytes = 5 WHERE id = '{reserved.Video.Id}'").SqlState);
        Assert.Equal("23514", Refused($"DELETE FROM content.videos WHERE id = '{reserved.Video.Id}'").SqlState);
        Assert.Equal("23514", Refused("TRUNCATE content.version_videos").SqlState);

        // A reservation belongs to a Draft of a Video item in its class.
        var note = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, Items, author,
            new CreateTextNoteRequest("Topic", Anchors(Class6).Topic, [new(language, "A note", "Body")])), HttpStatusCode.Created);
        Assert.Contains("Draft of an Active Video item", Refused(
            "INSERT INTO content.videos (id, item_id, version_id, class_id, status, max_bytes, max_duration_seconds, created_by, created_at, status_changed_at) " +
            $"VALUES ('{Guid.NewGuid()}', '{note.Item.Id}', '{Version(note, 1).Id}', '{Class6}', 'Reserved', 1048576, 900, '{author.UserId}', now(), now())").MessageText, StringComparison.Ordinal);

        // A link needs a video of the same item that is not finished badly.
        var otherDraft = await CreateAsync(author, "Topic", Anchors(Class6).Topic, "Other item");
        var otherVideo = await ReserveAsync(author, otherDraft.Item.Id);
        Assert.Contains("belongs to its item", Refused(
            $"UPDATE content.version_videos SET video_id = '{otherVideo.Video.Id}' WHERE version_id = '{versionId}'").MessageText, StringComparison.Ordinal);

        // The status function: idempotent, limits enforced, final statuses never change.
        Assert.Equal("AwaitingUpload|Processing|", Record(reserved.Video.Id, "Processing", size: 100));
        Assert.Equal("Processing|Processing|", Record(reserved.Video.Id, "Processing", size: 100));
        Assert.Equal("Processing|Ready|", Record(reserved.Video.Id, "Ready", size: 100, duration: 60));
        Assert.Equal("Ready|Ready|", Record(reserved.Video.Id, "Failed", failure: "ProviderError"));
        Assert.Equal("Ready", _api.Db.Single($"SELECT status FROM content.videos WHERE id = '{reserved.Video.Id}'"));

        // Now the database accepts the submit (the API would do the same).
        _api.Db.Execute(submit);
        Assert.Contains("only while it is a Draft", Refused($"DELETE FROM content.version_videos WHERE version_id = '{versionId}'").MessageText, StringComparison.Ordinal);
        Assert.Contains("only while it is a Draft", Refused(
            $"INSERT INTO content.version_videos (version_id, video_id, linked_at) VALUES ('{versionId}', '{reserved.Video.Id}', now())").MessageText.Replace("\n", " ", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- Students (L3.2b-1: video lessons and playback)

    [Fact]
    public async Task Students_SeeAPublishedVideoLesson_OpenOnlyWithTheirEntitlement_NeverAsAPreview()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var anchors = Anchors(Class6);
        var published = await PublishedVideoAsync(author, reviewer, anchors.Topic, "Published video");
        var student = await StudentAsync(Class6);
        var list = $"/api/v1/me/content?anchorKind=Topic&anchorId={anchors.Topic}";

        // Without an entitlement: listed by its title, locked; neither its text nor its video opens.
        var entry = Assert.Single((await ReadAsync<PagedResponse<StudentContentItemResponse>>(await _api.SendAsync(HttpMethod.Get, list, student))).Items);
        Assert.Equal((published.Item.Id, "Video", "Locked", "Published video", "Note"), (entry.Id, entry.ContentType, entry.Access, entry.Text.Title, entry.Kind));
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, StudentItem(published.Item.Id), student), HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);
        await AssertProblemAsync(await PlayRawAsync(student, published.Item.Id), HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);

        // P4, OB-7 (b): a free-preview designation never unlocks a video, even one stored behind the API's back.
        _api.Db.Execute($"UPDATE content.items SET is_preview = true WHERE id = '{published.Item.Id}'");
        Assert.Equal("Locked", Assert.Single((await ReadAsync<PagedResponse<StudentContentItemResponse>>(await _api.SendAsync(HttpMethod.Get, list, student))).Items).Access);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, StudentItem(published.Item.Id), student), HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);
        await AssertProblemAsync(await PlayRawAsync(student, published.Item.Id), HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);
        Assert.Equal("0", PlaybackAudits(published.Item.Id));

        // With the entitlement: the title and description of the published version, no files, Subscribed (never Preview).
        factory.Entitlements.Grant(student.UserId, Class6);
        Assert.Equal("Subscribed", Assert.Single((await ReadAsync<PagedResponse<StudentContentItemResponse>>(await _api.SendAsync(HttpMethod.Get, list, student))).Items).Access);
        var detail = await ReadAsync<StudentContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Get, StudentItem(published.Item.Id), student));
        Assert.Equal(("Video", "Subscribed", "Published video", "What the lesson covers.", 0), (detail.ContentType, detail.Access, detail.Title, detail.Body, detail.Files.Count));

        // No staff video endpoint is open to a Student.
        await AssertProblemAsync(await RefreshRawAsync(student, published), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await PreviewRawAsync(student, published), HttpStatusCode.Forbidden, "auth.forbidden");
    }

    [Fact]
    public async Task PlayVideo_WithTheEntitlement_GivesAFreshTenMinuteAddress_AuditedWithMetadataOnly_NeverLoggedOrStored()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var published = await PublishedVideoAsync(author, reviewer, Anchors(Class6).Topic, "Playable");
        var student = await StudentAsync(Class6);
        factory.Entitlements.Grant(student.UserId, Class6);

        var addresses = new List<string>();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var response = await PlayRawAsync(student, published.Item.Id);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
            var playback = (await response.Content.ReadFromJsonAsync<StudentVideoPlaybackResponse>())!;
            Assert.Equal(VideoOptions.FakeProvider, playback.Provider);
            Assert.StartsWith("fake://preview/", playback.Url, StringComparison.Ordinal);
            // P2: ten minutes from now (the provider's clock).
            Assert.InRange(playback.ExpiresAt - factory.Clock.GetUtcNow(), TimeSpan.FromMinutes(9), TimeSpan.FromMinutes(10));
            addresses.Add(playback.Url);
        }

        Assert.Equal(2, addresses.Distinct(StringComparer.Ordinal).Count());

        // P5: one audit event per issue: the Student, the item, the time and the outcome; never the address.
        var issued = _api.Db.Rows(
            "SELECT entity_type, actor_user_id::text, actor_role, outcome, " +
            "(SELECT coalesce(string_agg(key, ',' ORDER BY key), '') FROM jsonb_object_keys(coalesce(metadata, '{}'::jsonb)) AS key), " +
            "coalesce(changes::text, '{}') FROM audit.audit_logs " +
            $"WHERE entity_id = '{published.Item.Id}' AND action = 'content.video_playback_issued' ORDER BY occurred_at");
        Assert.Equal(2, issued.Count);
        // The audit writer's own trace id is the only metadata (correlation); no address, token or provider id.
        Assert.All(issued, row => Assert.Equal(["content_item", student.UserId.ToString(), "Student", "Success", "traceId", "{}"], row));
        foreach (var address in addresses)
        {
            Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE audit_logs::text LIKE '%{address[15..]}%'"));
            Assert.DoesNotContain(factory.Logs.All, line => line.Contains(address[15..], StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task PlayVideo_IsNotFound_ForAnythingButAVisiblePublishedVideoLessonOfAnApprovedClass()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6, Class9);
        var anchors = Anchors(Class6);
        var published = await PublishedVideoAsync(author, reviewer, anchors.Topic, "Scoped");
        var draft = await CreateAsync(author, "Topic", anchors.Topic, "Never published");
        var otherClass = await PublishedVideoAsync(author, reviewer, Anchors(Class9).Topic, "Another class");
        var note = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, Items, author,
            new CreateTextNoteRequest("Topic", anchors.Topic, [new(DefaultLanguage, "A text lesson", "Text.")])), HttpStatusCode.Created);
        note = await ActAsync(reviewer, await ActAsync(author, note, null, "submit"), null, "approve-and-publish");

        var student = await StudentAsync(Class6);
        factory.Entitlements.Grant(student.UserId, Class6);
        factory.Entitlements.Grant(student.UserId, Class9);
        foreach (var itemId in new[] { Guid.NewGuid(), draft.Item.Id, otherClass.Item.Id, note.Item.Id })
        {
            await AssertProblemAsync(await PlayRawAsync(student, itemId), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        }

        // A Student without any approved class, and a lesson below an academic item that is no longer published.
        var unapproved = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.ConfirmEmail(_api.Db, unapproved.UserId);
        factory.Entitlements.Grant(unapproved.UserId, Class6);
        await AssertProblemAsync(await PlayRawAsync(unapproved, published.Item.Id), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        _api.Db.Execute($"UPDATE academic.topics SET status = 'Draft', published_at = NULL WHERE id = '{anchors.Topic}'");
        await AssertProblemAsync(await PlayRawAsync(student, published.Item.Id), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);

        // Staff use the admin preview: the Student endpoint refuses them; without a session it is 401.
        await AssertProblemAsync(await PlayRawAsync(author, otherClass.Item.Id), HttpStatusCode.Forbidden, "auth.forbidden");
        using (var client = factory.CreateClient())
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, PlaybackPath(published.Item.Id));
            request.Headers.Add("Origin", TestFrontend.Origin);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(request)).StatusCode);
        }

        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'content.video_playback_issued' AND actor_user_id IN ('{student.UserId}', '{unapproved.UserId}', '{author.UserId}')"));
    }

    [Fact]
    public async Task PlayVideo_PlaysOnlyThePublishedVersionsReadyVideo()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var published = await PublishedVideoAsync(author, reviewer, Anchors(Class6).Topic, "Published version");
        var student = await StudentAsync(Class6);
        factory.Entitlements.Grant(student.UserId, Class6);

        // A newer Draft with its own upload still waiting: the published version's video still plays.
        var withDraft = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{published.Item.Id}/versions", author,
            new CreateContentVersionRequest(Version(published, 1).Id, published.Item.Version)), HttpStatusCode.Created);
        var pending = await ReadAsync<ContentVideoUploadResponse>(await ReserveRawAsync(author, withDraft, Version(withDraft, 2)));
        Assert.Equal("AwaitingUpload", pending.Video.Status);
        Assert.Equal(HttpStatusCode.OK, (await PlayRawAsync(student, published.Item.Id)).StatusCode);

        // The published version's video not Ready (or missing), which the database never allows on its own: 422.
        var video = Version(published, 1).Video!.Id;
        _api.Db.Execute($"BEGIN; SET LOCAL session_replication_role = replica; UPDATE content.videos SET status = 'Processing', ready_at = NULL WHERE id = '{video}'; COMMIT;");
        await AssertProblemAsync(await PlayRawAsync(student, published.Item.Id), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VideoPlaybackNotReady);
        _api.Db.Execute($"BEGIN; SET LOCAL session_replication_role = replica; DELETE FROM content.version_videos WHERE version_id = '{Version(published, 1).Id}'; COMMIT;");
        await AssertProblemAsync(await PlayRawAsync(student, published.Item.Id), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VideoPlaybackNotReady);
        Assert.Equal("1", PlaybackAudits(published.Item.Id));
    }

    [Fact]
    public async Task PlayVideo_ProviderUnavailable_Is503_AndNothingIsAudited()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var published = await PublishedVideoAsync(author, reviewer, Anchors(Class6).Topic, "Provider down");
        var student = await StudentAsync(Class6);
        factory.Entitlements.Grant(student.UserId, Class6);

        // The fake provider down throws what an unconfigured provider (UnavailableVideoProvider) throws.
        factory.Provider.Unavailable = true;
        try
        {
            using var response = await PlayRawAsync(student, published.Item.Id);
            Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
            await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, ContentErrorCodes.VideoProviderUnavailable);
        }
        finally
        {
            factory.Provider.Unavailable = false;
        }

        Assert.Equal("0", PlaybackAudits(published.Item.Id));
        Assert.Equal(HttpStatusCode.OK, (await PlayRawAsync(student, published.Item.Id)).StatusCode);
    }

    [Fact]
    public async Task PlayVideo_LimitsFivePerLessonAndTwentyPerStudent_429_RecordingEachViolationOnce()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var anchors = Anchors(Class6);
        var first = await PublishedVideoAsync(author, reviewer, anchors.Topic, "Limited one");
        var second = await PublishedVideoAsync(author, reviewer, anchors.Topic, "Limited two");
        var student = await StudentAsync(Class6);
        var other = await StudentAsync(Class6);
        factory.Entitlements.Grant(student.UserId, Class6);
        factory.Entitlements.Grant(other.UserId, Class6);

        // Five per lesson; every request counts toward the twenty per Student, refused ones too.
        var statuses = new List<HttpStatusCode>();
        for (var attempt = 1; attempt <= 20; attempt++)
        {
            using var response = await PlayRawAsync(student, first.Item.Id);
            statuses.Add(response.StatusCode);
            Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
            if (attempt == 6)
            {
                Assert.True(int.Parse(response.Headers.GetValues("Retry-After").Single(), CultureInfo.InvariantCulture) >= 1);
                await AssertProblemAsync(response, HttpStatusCode.TooManyRequests, "rate_limit.exceeded");
            }
        }

        Assert.Equal([.. Enumerable.Repeat(HttpStatusCode.OK, 5), .. Enumerable.Repeat(HttpStatusCode.TooManyRequests, 15)], statuses);

        // The twenty-first request, on another lesson too, is over the Student's limit.
        await AssertProblemAsync(await PlayRawAsync(student, second.Item.Id), HttpStatusCode.TooManyRequests, "rate_limit.exceeded");
        await AssertProblemAsync(await PlayRawAsync(student, first.Item.Id), HttpStatusCode.TooManyRequests, "rate_limit.exceeded");

        // Another Student is not affected.
        Assert.Equal(HttpStatusCode.OK, (await PlayRawAsync(other, first.Item.Id)).StatusCode);

        // Five issues; each limit's violation recorded once (a security event), however many requests were refused.
        Assert.Equal("5", PlaybackAudits(first.Item.Id, student.UserId));
        Assert.Equal("0", PlaybackAudits(second.Item.Id, student.UserId));
        Assert.Equal(
            [$"{first.Item.Id}|Failure|per_video", $"{second.Item.Id}|Failure|per_student"],
            _api.Db.Rows(
                "SELECT entity_id || '|' || outcome || '|' || (metadata ->> 'rule') FROM audit.audit_logs " +
                $"WHERE actor_user_id = '{student.UserId}' AND action = 'content.video_playback_rate_limited' ORDER BY occurred_at")
                .Select(row => row[0]).ToArray());
    }

    [Fact]
    public async Task PlayVideo_NeedsTheCsrfToken_AndRefusesWithoutOneBeforeAnythingRuns()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var published = await PublishedVideoAsync(author, reviewer, Anchors(Class6).Topic, "CSRF");
        var student = await StudentAsync(Class6);
        factory.Entitlements.Grant(student.UserId, Class6);

        for (var attempt = 0; attempt < 6; attempt++)
        {
            using var client = factory.CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, PlaybackPath(published.Item.Id));
            request.Headers.Add("Origin", TestFrontend.Origin);
            request.Headers.Add("Cookie", student.Cookie);
            await AssertProblemAsync(await client.SendAsync(request), HttpStatusCode.Forbidden, "auth.csrf_invalid");
        }

        // Refused before the endpoint: nothing issued or recorded, and no request counted toward the limits.
        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE actor_user_id = '{student.UserId}' AND action LIKE 'content.video_playback%'"));
        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.Equal(HttpStatusCode.OK, (await PlayRawAsync(student, published.Item.Id)).StatusCode);
        }
    }

    // ---------------------------------------------------------------- the endpoints

    [Fact]
    public async Task Endpoints_AreExactlyTheVideoRoutes_RefuseAStudent_AndWritesNeedTheCsrfToken()
    {
        var mapped = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(endpoint => (endpoint, template: endpoint.RoutePattern.RawText!.TrimStart('/')))
            .Where(entry => entry.template.StartsWith("api/v{version:apiVersion}/content/video", StringComparison.Ordinal))
            .SelectMany(entry => (entry.endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Select(method => $"{method} {entry.template}"))
            .Order(StringComparer.Ordinal);
        const string Route = "api/v{version:apiVersion}/content/";
        Assert.Equal(
            new[]
            {
                $"DELETE {Route}videos/{{itemId:guid}}/versions/{{versionId:guid}}/video",
                $"HEAD {Route}video-uploads/fake/{{token:length(64)}}",
                $"PATCH {Route}video-uploads/fake/{{token:length(64)}}",
                $"POST {Route}videos",
                $"POST {Route}videos/{{itemId:guid}}/versions/{{versionId:guid}}/preview",
                $"POST {Route}videos/{{itemId:guid}}/versions/{{versionId:guid}}/refresh",
                $"POST {Route}videos/{{itemId:guid}}/versions/{{versionId:guid}}/upload",
                $"PUT {Route}videos/{{itemId:guid}}/versions/{{versionId:guid}}",
            }.Order(StringComparer.Ordinal),
            mapped);

        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author, "Topic", Anchors(Class6).Topic, "Endpoints");
        var reserved = await ReserveAsync(author, draft.Item.Id);
        var path = VersionPath(draft, Version(draft, 1));
        var student = await StudentAsync(Class6);
        var calls = new (HttpMethod Method, string Path, HttpContent? Body)[]
        {
            (HttpMethod.Post, Videos, JsonContent.Create(new CreateVideoRequest("Topic", Anchors(Class6).Topic, [new(DefaultLanguage, "T", "D")]))),
            (HttpMethod.Put, path, JsonContent.Create(new SaveVideoDraftRequest(Version(draft, 1).Version, [new(DefaultLanguage, "T", "D")]))),
            (HttpMethod.Post, $"{path}/upload", JsonContent.Create(new ReserveVideoUploadRequest(Version(draft, 1).Version, 2_048))),
            (HttpMethod.Post, $"{path}/refresh", null),
            (HttpMethod.Post, $"{path}/preview", null),
            (HttpMethod.Delete, $"{path}/video", null),
            (HttpMethod.Patch, reserved.UploadUrl, Chunk(64)),
        };
        var before = _api.Db.Single($"SELECT count(*) || '|' || string_agg(status, ',' ORDER BY id) FROM content.videos WHERE item_id = '{draft.Item.Id}'");
        foreach (var (method, target, body) in calls)
        {
            // A Student: 403 before anything runs.
            await AssertProblemAsync(await ContentAssetTestKit.SendAsync(factory, method, target, student, body), HttpStatusCode.Forbidden, "auth.forbidden");
        }

        foreach (var (method, target, _) in calls.Where(call => call.Method != HttpMethod.Get))
        {
            // The author without the CSRF token: refused before anything runs.
            using var client = factory.CreateClient();
            using var request = new HttpRequestMessage(method, target);
            request.Headers.Add("Origin", TestFrontend.Origin);
            request.Headers.Add("Cookie", author.Cookie);
            await AssertProblemAsync(await client.SendAsync(request), HttpStatusCode.Forbidden, "auth.csrf_invalid");
        }

        // The upload's offset (HEAD) is a read, without a body: a Student is refused too.
        using (var head = await ContentAssetTestKit.SendAsync(factory, HttpMethod.Head, reserved.UploadUrl, student, null))
        {
            Assert.Equal(HttpStatusCode.Forbidden, head.StatusCode);
        }

        Assert.Equal(before, _api.Db.Single($"SELECT count(*) || '|' || string_agg(status, ',' ORDER BY id) FROM content.videos WHERE item_id = '{draft.Item.Id}'"));
        Assert.Equal(0, await OffsetAsync(author, reserved.UploadUrl));
        Assert.Equal("AwaitingUpload", (await RefreshAsync(author, draft)).Status);
    }

    // ---------------------------------------------------------------- the fake upload token (review L1)

    [Fact]
    public async Task FakeUploadToken_NeverReachesTheLogsOrAnErrorResponse()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author, "Topic", Anchors(Class6).Topic, "Token stays secret");
        var reserved = await ReserveAsync(author, draft.Item.Id);
        var token = reserved.UploadUrl[(reserved.UploadUrl.LastIndexOf('/') + 1)..];
        Assert.Equal(64, token.Length);
        var unknown = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var unknownUrl = reserved.UploadUrl[..^token.Length] + unknown;
        const string Redacted = "/api/v1/content/video-uploads/fake/redacted-token";

        // Without the CSRF token: refused (and logged) by the CSRF check.
        using (var client = factory.CreateClient())
        using (var request = new HttpRequestMessage(HttpMethod.Patch, reserved.UploadUrl))
        {
            request.Headers.Add("Origin", TestFrontend.Origin);
            request.Headers.Add("Cookie", author.Cookie);
            request.Headers.Add("Tus-Resumable", "1.0.0");
            request.Headers.Add("Upload-Offset", "0");
            request.Content = Chunk(64);
            using var refused = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.DoesNotContain(token, await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // An unknown token: a ProblemDetails whose instance is the redacted path (the offset lookup is 404, too).
        using (var head = await ContentAssetTestKit.SendAsync(factory, HttpMethod.Head, unknownUrl, author, null))
        {
            Assert.Equal(HttpStatusCode.NotFound, head.StatusCode);
        }

        using (var missing = await UploadAsync(author, unknownUrl, 64))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
            var body = await missing.Content.ReadAsStringAsync();
            Assert.DoesNotContain(unknown, body, StringComparison.Ordinal);
            using var problem = System.Text.Json.JsonDocument.Parse(body);
            Assert.Equal(Redacted, problem.RootElement.GetProperty("instance").GetString());
        }

        // The real upload still works (routing captured the token before the path was redacted); a second use is refused.
        using (var upload = await UploadAsync(author, reserved.UploadUrl, 2_048))
        {
            Assert.Equal(HttpStatusCode.NoContent, upload.StatusCode);
        }

        using (var again = await UploadAsync(author, reserved.UploadUrl, 2_048))
        {
            Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
            Assert.DoesNotContain(token, await again.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        // No log event carries either token, and the request log still records each request, with the redacted path.
        var logs = factory.Logs.All;
        var leaked = logs.Where(entry => entry.Contains(token, StringComparison.Ordinal) || entry.Contains(unknown, StringComparison.Ordinal)).ToArray();
        Assert.True(leaked.Length == 0, string.Join(Environment.NewLine, leaked));
        Assert.True(logs.Count(entry => entry.Contains($"RequestPath=\"{Redacted}\"", StringComparison.Ordinal)) >= 4, string.Join(Environment.NewLine, logs));
        Assert.Contains(logs, entry => entry.Contains(Redacted, StringComparison.Ordinal) && entry.Contains("anti-forgery", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Ready", (await RefreshAsync(author, draft)).Status);
    }

    [Fact]
    public async Task FakeUploadToken_UnhandledException_NeverReachesTheLogsOrTheErrorResponse()
    {
        // The exception handler clears the endpoint and route values before GlobalExceptionHandler logs (review F1).
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author, "Topic", Anchors(Class6).Topic, "Token stays secret on errors");
        var reserved = await ReserveAsync(author, draft.Item.Id);
        var token = reserved.UploadUrl[(reserved.UploadUrl.LastIndexOf('/') + 1)..];
        Assert.Equal(64, token.Length);
        const string Redacted = "/api/v1/content/video-uploads/fake/redacted-token";

        // A browser request (Origin and CSRF token) that passes every check, then fails in the action.
        using (var client = factory.CreateBrowserClient())
        using (var request = new HttpRequestMessage(HttpMethod.Patch, reserved.UploadUrl))
        {
            request.Headers.Add("Cookie", author.Cookie);
            request.Headers.Add(FailingFakeUploadFilter.Header, "1");
            request.Headers.Add("Tus-Resumable", "1.0.0");
            request.Headers.Add("Upload-Offset", "0");
            request.Content = Chunk(2_048);
            using var failed = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
            var body = await failed.Content.ReadAsStringAsync();
            Assert.DoesNotContain(token, body, StringComparison.Ordinal);
            using var problem = System.Text.Json.JsonDocument.Parse(body);
            Assert.Equal(Redacted, problem.RootElement.GetProperty("instance").GetString());
        }

        // The action received the real token (routing captured it before the path was redacted).
        Assert.Contains(token, factory.FailingUploads.Tokens);

        // No log event of the failed request carries the token: the exception handler's error event, with its RequestPath,
        // and the request log both read the redacted path.
        var logs = factory.Logs.All;
        var leaked = logs.Where(entry => entry.Contains(token, StringComparison.Ordinal)).ToArray();
        Assert.True(leaked.Length == 0, string.Join(Environment.NewLine, leaked));
        Assert.Contains(logs, entry => entry.StartsWith("Unhandled exception for", StringComparison.Ordinal)
                                       && entry.Contains($"RequestPath=\"{Redacted}\"", StringComparison.Ordinal)
                                       && entry.Contains("Test failure in the fake upload action.", StringComparison.Ordinal));

        // The failed request never reached the upload: the token still works once.
        using (var upload = await UploadAsync(author, reserved.UploadUrl, 2_048))
        {
            Assert.Equal(HttpStatusCode.NoContent, upload.StatusCode);
        }
    }

    // ---------------------------------------------------------------- helpers

    private async Task<(TestSessions.SignedIn Author, TestSessions.SignedIn Reviewer)> TwoAdminsAsync(params Guid[] classes)
    {
        ResetPermissions();
        GrantAcademicAdmin(Permissions.ContentAuthor, Permissions.ContentReview, Permissions.ContentWithdraw);
        return (await AdminAsync(classes), await AdminAsync(classes));
    }

    private async Task<TestSessions.SignedIn> AdminAsync(params Guid[] classes)
    {
        var admin = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        var granter = await TestSessions.CreateAsync(factory);
        TestClassAccess.Assign(_api.Db, admin, granter.UserId, classes);
        return admin;
    }

    private async Task<TestSessions.SignedIn> StudentAsync(params Guid[] classes)
    {
        var approver = await TestSessions.CreateAsync(factory);
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.ConfirmEmail(_api.Db, student.UserId);
        TestClassAccess.Approve(_api.Db, student.UserId, approver.UserId, classes);
        return student;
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

    private (Guid Subject, Guid Chapter, Guid Topic, Guid Subtopic) Anchors(Guid classId)
    {
        var subject = _api.InsertSubject(classId, $"L3V{Random.Shared.Next(10000, 99999)}");
        var chapter = _api.InsertChild("chapters", "subject_id", subject);
        var topic = _api.InsertChild("topics", "chapter_id", chapter);
        var subtopic = _api.InsertChild("subtopics", "topic_id", topic);
        // Published, so their content can be published too.
        foreach (var (table, id) in new[] { ("subjects", subject), ("chapters", chapter), ("topics", topic), ("subtopics", subtopic) })
        {
            _api.Db.Execute($"UPDATE academic.{table} SET status = 'Published', published_at = now(), first_published_at = now() WHERE id = '{id}'");
        }

        return (subject, chapter, topic, subtopic);
    }

    private Task<HttpResponseMessage> CreateRawAsync(TestSessions.SignedIn caller, string anchorKind, Guid anchor, string title) =>
        _api.SendAsync(HttpMethod.Post, Videos, caller, new CreateVideoRequest(anchorKind, anchor, [new(DefaultLanguage, title, "What the lesson covers.")]));

    private async Task<ContentItemDetailResponse> CreateAsync(TestSessions.SignedIn caller, string anchorKind, Guid anchor, string title) =>
        await ReadAsync<ContentItemDetailResponse>(await CreateRawAsync(caller, anchorKind, anchor, title), HttpStatusCode.Created);

    private static string VersionPath(ContentItemDetailResponse item, ContentVersionResponse version) => $"{Videos}/{item.Item.Id}/versions/{version.Id}";

    private Task<HttpResponseMessage> SendAsync(TestSessions.SignedIn caller, string path, object? body = null) =>
        _api.SendAsync(HttpMethod.Post, path, caller, body);

    /// <summary>The size every helper upload sends unless a test says otherwise.</summary>
    private const long DefaultSize = 2_048;

    private Task<HttpResponseMessage> ReserveRawAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, ContentVersionResponse version, long size = DefaultSize) =>
        SendAsync(caller, $"{VersionPath(item, version)}/upload", new ReserveVideoUploadRequest(version.Version, size));

    /// <summary>Reserves an upload of <paramref name="size"/> bytes for the item's (fresh) first version.</summary>
    private async Task<ContentVideoUploadResponse> ReserveAsync(TestSessions.SignedIn author, Guid itemId, long size = DefaultSize)
    {
        var current = await GetAsync(author, itemId);
        return await ReadAsync<ContentVideoUploadResponse>(await ReserveRawAsync(author, current, Version(current, 1), size));
    }

    private Task<HttpResponseMessage> RefreshRawAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item) =>
        SendAsync(caller, $"{VersionPath(item, Version(item, 1))}/refresh");

    private async Task<ContentVideoResponse> RefreshAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item) =>
        await ReadAsync<ContentVideoResponse>(await RefreshRawAsync(caller, item));

    private Task<HttpResponseMessage> PreviewRawAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item) =>
        SendAsync(caller, $"{VersionPath(item, Version(item, 1))}/preview");

    private static string StudentItem(Guid itemId) => $"/api/v1/me/content/items/{itemId}";

    private static string PlaybackPath(Guid itemId) => $"/api/v1/me/content/items/{itemId}/video-playback";

    /// <summary>A Student's playback request, as the browser sends it (Origin and CSRF token).</summary>
    private Task<HttpResponseMessage> PlayRawAsync(TestSessions.SignedIn caller, Guid itemId) => SendAsync(caller, PlaybackPath(itemId));

    /// <summary>The number of playback issues recorded for an item (by one Student, when given).</summary>
    private string PlaybackAudits(Guid itemId, Guid? studentId = null) =>
        _api.Db.Single(
            $"SELECT count(*) FROM audit.audit_logs WHERE entity_id = '{itemId}' AND action = 'content.video_playback_issued'" +
            (studentId is { } id ? $" AND actor_user_id = '{id}'" : string.Empty));

    /// <summary>The whole file as one (final) tus chunk from offset 0.</summary>
    private Task<HttpResponseMessage> UploadAsync(TestSessions.SignedIn caller, string uploadUrl, int size) =>
        PatchAsync(caller, uploadUrl, 0, Chunk(size));

    /// <summary>A browser tus PATCH (Origin and CSRF token added); <paramref name="headers"/> replace the defaults.</summary>
    private Task<HttpResponseMessage> PatchAsync(TestSessions.SignedIn caller, string uploadUrl, long offset, HttpContent content, params (string Name, string? Value)[] headers)
    {
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Tus-Resumable"] = "1.0.0",
            ["Upload-Offset"] = offset.ToString(CultureInfo.InvariantCulture),
        };
        foreach (var (name, value) in headers)
        {
            values[name] = value;
        }

        return SendWithHeadersAsync(caller, uploadUrl, content, values);
    }

    private async Task<HttpResponseMessage> SendWithHeadersAsync(TestSessions.SignedIn caller, string path, HttpContent content, IReadOnlyDictionary<string, string?> headers)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Patch, path) { Content = content };
        request.Headers.Add("Accept-Language", "en");
        request.Headers.Add("Cookie", caller.Cookie);
        foreach (var (name, value) in headers.Where(header => header.Value is not null))
        {
            request.Headers.Add(name, value);
        }

        return await client.SendAsync(request);
    }

    /// <summary>The fake upload's <c>Upload-Offset</c> (or <c>Upload-Length</c>) from a HEAD request.</summary>
    private async Task<long> OffsetAsync(TestSessions.SignedIn caller, string uploadUrl, bool length = false)
    {
        using var response = await ContentAssetTestKit.SendAsync(factory, HttpMethod.Head, uploadUrl, caller, null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(("no-store", "1.0.0"), (response.Headers.CacheControl?.ToString(), response.Headers.GetValues("Tus-Resumable").Single()));
        return long.Parse(response.Headers.GetValues(length ? "Upload-Length" : "Upload-Offset").Single(), CultureInfo.InvariantCulture);
    }

    private static ByteArrayContent Chunk(long size, string contentType = "application/offset+octet-stream")
    {
        var content = new ByteArrayContent(ContentAssetTestKit.Pdf(checked((int)size)));
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        return content;
    }

    private async Task<ContentItemDetailResponse> PublishedVideoAsync(TestSessions.SignedIn author, TestSessions.SignedIn reviewer, Guid topic, string title)
    {
        var draft = await CreateAsync(author, "Topic", topic, title);
        var reserved = await ReserveAsync(author, draft.Item.Id);
        using (var upload = await UploadAsync(author, reserved.UploadUrl, 2_048))
        {
            Assert.Equal(HttpStatusCode.NoContent, upload.StatusCode);
        }

        Assert.Equal("Ready", (await RefreshAsync(author, draft)).Status);
        return await ActAsync(reviewer, await ActAsync(author, await GetAsync(author, draft.Item.Id), null, "submit"), null, "approve-and-publish");
    }

    private Task<HttpResponseMessage> ActRawAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, ContentVersionResponse? version, string operation)
    {
        var target = item.Versions.Single(candidate => candidate.Id == (version ?? Version(item, 1)).Id);
        return SendAsync(caller, $"{Items}/{item.Item.Id}/versions/{target.Id}/{operation}", new ContentVersionActionRequest(target.Version));
    }

    private async Task<ContentItemDetailResponse> ActAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, ContentVersionResponse? version, string operation) =>
        await ReadAsync<ContentItemDetailResponse>(await ActRawAsync(caller, item, version, operation));

    private async Task<ContentItemDetailResponse> GetAsync(TestSessions.SignedIn caller, Guid itemId) =>
        await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"{Items}/{itemId}", caller));

    private static ContentVersionResponse Version(ContentItemDetailResponse item, int number) => item.Versions.Single(version => version.Number == number);

    private static (string Status, string? Failure) Pair(ContentVideoResponse video) => (video.Status, video.FailureCode);

    private string Audit(Guid entityId, string column) =>
        _api.Db.Single($"SELECT {column} FROM audit.audit_logs WHERE entity_id = '{entityId}' ORDER BY occurred_at LIMIT 1");

    private string AuditOf(Guid versionId, string action, string expression, bool latest = false) =>
        _api.Db.Single($"SELECT {expression} FROM audit.audit_logs WHERE entity_id = '{versionId}' AND action = '{action}' ORDER BY occurred_at {(latest ? "DESC" : "ASC")} LIMIT 1");

    private string Record(Guid videoId, string status, long? size = null, int? duration = null, string? failure = null) =>
        _api.Db.Single(
            "SELECT previous_status || '|' || current_status || '|' || coalesce(failure_code, '') FROM content.record_video_status(" +
            $"'{videoId}', '{status}', NULL, NULL, {(size is null ? "NULL" : size)}, {(duration is null ? "NULL" : duration)}, " +
            $"{(failure is null ? "NULL" : $"'{failure}'")}, now())");

    /// <summary>The refusal of a statement (run as the superuser, outside the API).</summary>
    private PostgresException Refused(string sql) => Assert.Throws<PostgresException>(() => _api.Db.Execute(sql));
}

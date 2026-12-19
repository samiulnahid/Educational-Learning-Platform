using System.Net;
using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Application.Content.Videos.StatusSync;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Content;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Hosting;
using LearningPlatform.Infrastructure.Video;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Content;

/// <summary>
/// L3.2a B2 against a DISPOSABLE database (own container, the fake provider shared with the test API, decision D1; no
/// Cloudflare call anywhere): the claim (bounded, disjoint under concurrent runs, only pending videos with a provider
/// id, leases), the fenced record (a lost claim writes nothing), the atomic status and audit row (A4) and its parity with
/// the API's row (D4), idempotent repeated reports, the statuses the Worker may not set, and the run handler with the
/// A11 grace, the mass-Missing safeguard (D2) and the stop at a provider failure (D3). Every test first makes the videos
/// of earlier tests not due, so it sees only its own.
/// </summary>
public sealed class VideoStatusSyncTests(VideoApiFactory factory) : IClassFixture<VideoApiFactory>, IDisposable
{
    private const string Videos = "/api/v1/content/videos";
    private const string StatusChanged = "content.video_status_changed";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly VideoStatusSyncRun Run = new("b2run0123456789abcdef0123456789a", "0af7651916cd43dd8448eb211c80319c");

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    private string DefaultLanguage => _api.Db.Single("SELECT value #>> '{}' FROM platform.settings WHERE key = 'localization.default_language'");

    public void Dispose()
    {
        factory.Clock.Reset();
        factory.Provider.Unavailable = false;
    }

    // ---------------------------------------------------------------- the run, and parity with the API (A4, D4)

    [Fact]
    public async Task Sync_ChangesTheVideo_WithOneAuditRow_ThatMatchesTheApisRow()
    {
        var author = await AuthorAsync();
        var topic = Anchors().Topic;
        var viaApi = await CreateAsync(author, topic, "Via the API");
        var apiVideo = await ReserveAsync(author, viaApi);
        Quiesce();
        var viaWorker = await CreateAsync(author, topic, "Via the Worker");
        var workerVideo = await ReserveAsync(author, viaWorker);
        factory.Provider.Report(apiVideo.Video.Id, VideoProviderState.Ready, 2_048, 600);
        factory.Provider.Report(workerVideo.Video.Id, VideoProviderState.Ready, 2_048, 600);
        Assert.Equal("Ready", (await RefreshAsync(author, viaApi)).Status);

        var result = await SyncAsync();

        Assert.Equal(new VideoStatusSyncResult(1, 1, 1, 0, 0, 0, 0, VideoStatusSyncStop.Completed, null), result);
        Assert.Equal("Ready|600|2048", Video(workerVideo.Video.Id, "status || '|' || duration_seconds || '|' || size_bytes"));

        // One row each; the same action, outcome, entity type and change fields; the Worker's actor and role are null.
        var apiVersion = Version(viaApi).Id;
        var workerVersion = Version(viaWorker).Id;
        Assert.Equal("1", AuditCount(workerVersion));
        const string Shared = "action || '|' || outcome || '|' || entity_type || '|' || (changes - 'videoId')::text";
        Assert.Equal(AuditRow(apiVersion, Shared), AuditRow(workerVersion, Shared));
        Assert.Equal(
            """content.video_status_changed|Success|content_version|{"to": "Ready", "from": "AwaitingUpload", "sizeBytes": 2048, "failureCode": null, "durationSeconds": 600}""",
            AuditRow(workerVersion, Shared));
        Assert.Equal(
            $"{workerVideo.Video.Id}|{workerVersion}|null|null|{Run.CorrelationId}|null|null",
            AuditRow(workerVersion, "changes ->> 'videoId' || '|' || entity_id || '|' || coalesce(actor_user_id::text, 'null') || '|' || coalesce(actor_role, 'null') || '|' || correlation_id || '|' || coalesce(ip_address, 'null') || '|' || coalesce(user_agent, 'null')"));
        Assert.Equal(author.UserId.ToString(), AuditRow(apiVersion, "actor_user_id::text"));

        // The metadata: the API's fields (D4); the same class, anchor, type and version number; its own item and trace id.
        const string Keys = "(SELECT string_agg(k, ',' ORDER BY k) FROM jsonb_object_keys(metadata - 'traceId') k)";
        Assert.Equal("anchorId,anchorKind,classId,contentType,itemId,versionNumber", AuditRow(workerVersion, Keys));
        Assert.Equal(AuditRow(apiVersion, Keys), AuditRow(workerVersion, Keys));
        Assert.Equal(AuditRow(apiVersion, "(metadata - 'itemId' - 'traceId')::text"), AuditRow(workerVersion, "(metadata - 'itemId' - 'traceId')::text"));
        Assert.Equal($"{viaWorker.Item.Id}|{topic}|Topic|Video|1|{Run.TraceId}", AuditRow(workerVersion,
            "metadata ->> 'itemId' || '|' || (metadata ->> 'anchorId') || '|' || (metadata ->> 'anchorKind') || '|' || (metadata ->> 'contentType') || '|' || (metadata ->> 'versionNumber') || '|' || (metadata ->> 'traceId')"));

        // A ready video is never claimed again, so a later run writes nothing.
        MakeDue(workerVideo.Video.Id);
        Assert.Equal(0, (await SyncAsync()).Claimed);
        Assert.Equal("1", AuditCount(workerVersion));
    }

    [Fact]
    public async Task Sync_TheGrace_ThenTheMassMissingSafeguard_ThenASingleMissing()
    {
        var author = await AuthorAsync();
        var topic = Anchors().Topic;
        Quiesce();
        var missing = new List<ContentVideoUploadResponse>();
        for (var i = 0; i < 3; i++)
        {
            var reserved = await ReserveAsync(author, await CreateAsync(author, topic, $"Missing {i}"));
            factory.Provider.Report(reserved.Video.Id, VideoProviderState.Missing);
            missing.Add(reserved);
        }

        var ready = await ReserveAsync(author, await CreateAsync(author, topic, "Ready"));
        factory.Provider.Report(ready.Video.Id, VideoProviderState.Ready, 2_048, 600);

        // Before the upload address expired plus 15 minutes, Missing changes nothing (A11); Ready is applied. D2 counts
        // Missing reports, so three of four answers already set them aside (they would change nothing within the grace).
        var early = await SyncAsync();
        Assert.Equal((4, 1, 3), (early.Answered, early.Changed, early.Unchanged));
        Assert.Equal(3, early.MissingSuppressed);
        Assert.All(missing, video => Assert.Equal("AwaitingUpload", Video(video.Video.Id, "status")));

        // After the grace, three of three answers are Missing: none is applied (D2), and the claims are released.
        factory.Clock.Advance(missing[^1].UploadExpiresAt - factory.Clock.GetUtcNow() + ContentVideoHandlers.MissingGrace);
        missing.ForEach(video => MakeDue(video.Video.Id));
        var mass = await SyncAsync();
        Assert.Equal((3, 3, 0, 3), (mass.Answered, mass.MissingSuppressed, mass.Changed, mass.Unchanged));
        Assert.All(missing, video => Assert.Equal("AwaitingUpload|", Video(video.Video.Id, "status || '|' || coalesce(failure_code, '')")));
        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM content.video_status_checks WHERE claim_id IS NOT NULL AND video_id IN ({string.Join(", ", missing.Select(video => $"'{video.Video.Id}'"))})"));

        // One Missing report alone is below the minimum: it is applied.
        MakeDue(missing[0].Video.Id);
        var single = await SyncAsync();
        Assert.Equal((1, 0, 1), (single.Answered, single.MissingSuppressed, single.Changed));
        Assert.Equal("Failed|Missing", Video(missing[0].Video.Id, "status || '|' || failure_code"));
    }

    [Fact]
    public async Task Sync_AProviderFailure_StopsPolling_AndLeavesTheClaimsToTheirLease()
    {
        var author = await AuthorAsync();
        var topic = Anchors().Topic;
        Quiesce();
        var first = await ReserveAsync(author, await CreateAsync(author, topic, "First"));
        var second = await ReserveAsync(author, await CreateAsync(author, topic, "Second"));
        factory.Provider.Unavailable = true;

        var result = await SyncAsync();

        Assert.Equal((VideoStatusSyncStop.ProviderFailure, VideoProviderFailure.ServerError), (result.Stop, result.Failure));
        Assert.Equal((2, 0, 2), (result.Claimed, result.Answered, result.Unpolled));
        Assert.Equal("2", _api.Db.Single($"SELECT count(*) FROM content.video_status_checks WHERE claim_id IS NOT NULL AND video_id IN ('{first.Video.Id}', '{second.Video.Id}')"));
        Assert.Empty(await ClaimAsync(10)); // still leased
        Assert.Equal("AwaitingUpload", Video(first.Video.Id, "status"));
    }

    [Fact]
    public async Task Job_WithTheFakeProvider_NeverPolls()
    {
        var author = await AuthorAsync();
        Quiesce();
        var reserved = await ReserveAsync(author, await CreateAsync(author, Anchors().Topic, "Development"));
        factory.Provider.Report(reserved.Video.Id, VideoProviderState.Missing);
        factory.Clock.Advance(TimeSpan.FromDays(1));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var job = new VideoStatusSyncJob(
                scope.ServiceProvider.GetRequiredService<SyncVideoStatusesHandler>(),
                Options.Create(new VideoOptions { Provider = VideoOptions.FakeProvider }),
                NullLogger<VideoStatusSyncJob>.Instance);
            await job.RunAsync(CancellationToken.None);
        }

        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM content.video_status_checks WHERE video_id = '{reserved.Video.Id}'"));
        Assert.Equal("AwaitingUpload", Video(reserved.Video.Id, "status"));
        Assert.False(VideoStatusSyncJob.IsEnabled(new VideoOptions()));
        Assert.True(VideoStatusSyncJob.IsEnabled(new VideoOptions { Provider = VideoOptions.CloudflareStreamProvider }));
    }

    // ---------------------------------------------------------------- the claim

    [Fact]
    public async Task Claim_IsBounded_AndDisjointUnderConcurrentRuns_AndLeased()
    {
        var author = await AuthorAsync();
        var topic = Anchors().Topic;
        Quiesce();
        var ours = new List<Guid>();
        for (var i = 0; i < 6; i++)
        {
            ours.Add((await ReserveAsync(author, await CreateAsync(author, topic, $"Concurrent {i}"))).Video.Id);
        }

        var runs = await Task.WhenAll(ClaimAsync(4), ClaimAsync(4));

        Assert.All(runs, run => Assert.InRange(run.Count, 0, 4));
        Assert.Equal(6, runs.Sum(run => run.Count));
        Assert.Equal(ours.Order(), runs.SelectMany(run => run).Select(claim => claim.VideoId).Order());
        Assert.All(runs, run => Assert.True(run.Select(claim => claim.ClaimId).Distinct().Count() <= 1));
        Assert.NotEqual(runs[0][0].ClaimId, runs[1][0].ClaimId);
        Assert.All(runs.SelectMany(run => run), claim => Assert.Equal(
            (factory.Provider.ProviderIdOf(claim.VideoId), VideoStatus.AwaitingUpload), (claim.ProviderVideoId, claim.Status)));

        // Every one is leased: nothing more is due; the limit is 1 to 10 in the database too.
        Assert.Empty(await ClaimAsync(10));
        Assert.Equal(PostgresErrorCodes.InvalidParameterValue, Refused("SELECT * FROM content.claim_video_status_checks(11)").SqlState);
        Assert.Equal(PostgresErrorCodes.InvalidParameterValue, Refused("SELECT * FROM content.claim_video_status_checks(0)").SqlState);
    }

    [Fact]
    public async Task Claim_TakesOnlyPendingVideosWithAProviderId()
    {
        var author = await AuthorAsync();
        var topic = Anchors().Topic;
        Quiesce();
        var readyItem = await CreateAsync(author, topic, "Ready");
        var ready = await ReserveAsync(author, readyItem);
        factory.Provider.Report(ready.Video.Id, VideoProviderState.Ready, 2_048, 600);
        Assert.Equal("Ready", (await RefreshAsync(author, readyItem)).Status);
        var failedItem = await CreateAsync(author, topic, "Failed");
        var failed = await ReserveAsync(author, failedItem);
        factory.Provider.Report(failed.Video.Id, VideoProviderState.Failed);
        Assert.Equal("Failed", (await RefreshAsync(author, failedItem)).Status);
        var pending = await ReserveAsync(author, await CreateAsync(author, topic, "Pending"));

        var claimed = await ClaimAsync(10);

        Assert.Equal([pending.Video.Id], claimed.Select(claim => claim.VideoId));
    }

    // ---------------------------------------------------------------- the record: fencing, atomicity, idempotency

    [Fact]
    public async Task Record_IsFencedByTheClaim_AndAnEndedLeaseIsClaimedAgain()
    {
        var video = await PendingVideoAsync();
        var first = Assert.Single(await ClaimAsync(10));
        _api.Db.Execute($"UPDATE content.video_status_checks SET claimed_at = claimed_at - interval '5 minutes 1 second' WHERE video_id = '{video.Video.Id}'");
        var second = Assert.Single(await ClaimAsync(10));
        Assert.NotEqual(first.ClaimId, second.ClaimId);

        Assert.Equal(VideoCheckOutcome.LostClaim, await RecordAsync(first, Ready(video)));
        Assert.Equal("AwaitingUpload", Video(video.Video.Id, "status"));
        Assert.Equal("0", AuditCount(VersionOf(video)));

        Assert.Equal(VideoCheckOutcome.Changed, await RecordAsync(second, Ready(video)));
        Assert.Equal("Ready", Video(video.Video.Id, "status"));
        Assert.Equal("1", AuditCount(VersionOf(video)));
    }

    [Fact]
    public async Task Record_WritesTheStatusAndItsAuditRowAtomically()
    {
        var video = await PendingVideoAsync();
        var claim = Assert.Single(await ClaimAsync(10));

        // The audit insert fails: the status stays, the claim stays held (the release rolled back too).
        _api.Db.Execute("""
            CREATE FUNCTION public.b2_refuse_audit() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'b2 probe'; END; $$;
            CREATE TRIGGER b2_refuse_audit BEFORE INSERT ON audit.audit_logs FOR EACH ROW
                WHEN (NEW.action = 'content.video_status_changed') EXECUTE FUNCTION public.b2_refuse_audit();
            """);
        try
        {
            Assert.Equal("P0001", (await Assert.ThrowsAsync<PostgresException>(() => RecordAsync(claim, Ready(video)))).SqlState);
        }
        finally
        {
            _api.Db.Execute("DROP TRIGGER b2_refuse_audit ON audit.audit_logs; DROP FUNCTION public.b2_refuse_audit()");
        }

        Assert.Equal("AwaitingUpload", Video(video.Video.Id, "status"));
        Assert.Equal(claim.ClaimId.ToString(), _api.Db.Single($"SELECT claim_id::text FROM content.video_status_checks WHERE video_id = '{video.Video.Id}'"));
        Assert.Equal("0", AuditCount(VersionOf(video)));

        // The status write fails (a ready video needs its duration): no audit row either.
        var refused = await Assert.ThrowsAsync<PostgresException>(() => RecordAsync(claim, new VideoStatusChange(video.Video.Id, VideoStatus.Ready, SizeBytes: 2_048)));
        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Equal("AwaitingUpload", Video(video.Video.Id, "status"));
        Assert.Equal("0", AuditCount(VersionOf(video)));

        // Both succeed together.
        Assert.Equal(VideoCheckOutcome.Changed, await RecordAsync(claim, Ready(video)));
        Assert.Equal(("Ready", "1"), (Video(video.Video.Id, "status"), AuditCount(VersionOf(video))));
    }

    [Fact]
    public async Task Record_ARepeatedReport_ChangesOnce_WritesOneAuditRow_AndSchedulesTheNextCheck()
    {
        var video = await PendingVideoAsync();
        var processing = new VideoStatusChange(video.Video.Id, VideoStatus.Processing, SizeBytes: 2_048);

        Assert.Equal(VideoCheckOutcome.Changed, await RecordAsync(Assert.Single(await ClaimAsync(10)), processing));
        Assert.Equal("true|true|true", _api.Db.Single(
            "SELECT (claim_id IS NULL)::text || '|' || (checked_at IS NOT NULL)::text || '|' || (next_check_at = checked_at + interval '1 minute')::text " +
            $"FROM content.video_status_checks WHERE video_id = '{video.Video.Id}'"));
        Assert.Empty(await ClaimAsync(10)); // not due for a minute

        MakeDue(video.Video.Id);
        Assert.Equal(VideoCheckOutcome.Unchanged, await RecordAsync(Assert.Single(await ClaimAsync(10)), processing));
        MakeDue(video.Video.Id);
        Assert.Equal(VideoCheckOutcome.Unchanged, await RecordAsync(Assert.Single(await ClaimAsync(10)), null));

        Assert.Equal("Processing", Video(video.Video.Id, "status"));
        Assert.Equal("1", AuditCount(VersionOf(video)));
    }

    [Fact]
    public async Task Record_RefusesEverythingTheWorkerMayNotSet()
    {
        var video = await PendingVideoAsync();
        var claim = Assert.Single(await ClaimAsync(10));
        string Call(string status, string size = "NULL", string failure = "NULL", string correlation = "'run'", string trace = "NULL") =>
            $"SELECT * FROM content.record_video_status_check('{video.Video.Id}', '{claim.ClaimId}', {status}, {size}, NULL, {failure}, now(), {correlation}, {trace})";

        foreach (var sql in new[]
                 {
                     Call("'AwaitingUpload'"), Call("'Abandoned'"), Call("'Reserved'"), Call("'Failed'"), Call("'Failed'", failure: "'TooLarge'"),
                     Call("'Failed'", failure: "'NotAttached'"), Call("'Ready'", failure: "'Missing'"), Call("NULL", size: "1"),
                     Call("'Processing'", correlation: "'not a correlation id'"), Call("'Processing'", trace: "'XYZ'"),
                 })
        {
            Assert.Equal(PostgresErrorCodes.CheckViolation, Refused(sql).SqlState);
        }

        Assert.Equal("AwaitingUpload", Video(video.Video.Id, "status"));
        Assert.Equal("0", AuditCount(VersionOf(video)));
    }

    // ---------------------------------------------------------------- helpers

    private async Task<VideoStatusSyncResult> SyncAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<SyncVideoStatusesHandler>().RunOnceAsync(Run);
    }

    private async Task<IReadOnlyList<ClaimedVideoCheck>> ClaimAsync(int limit)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IVideoStatusSyncStore>().ClaimAsync(limit);
    }

    private async Task<VideoCheckOutcome> RecordAsync(ClaimedVideoCheck claim, VideoStatusChange? change)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IVideoStatusSyncStore>()
            .RecordAsync(new VideoCheckResult(claim, change, factory.Clock.GetUtcNow(), Run.CorrelationId, Run.TraceId));
    }

    private Guid VersionOf(ContentVideoUploadResponse video) => _versions[video.Video.Id];

    private static VideoStatusChange Ready(ContentVideoUploadResponse video) =>
        new(video.Video.Id, VideoStatus.Ready, SizeBytes: 2_048, DurationSeconds: 600);

    /// <summary>One new pending video, the only one due.</summary>
    private async Task<ContentVideoUploadResponse> PendingVideoAsync()
    {
        var author = await AuthorAsync();
        var item = await CreateAsync(author, Anchors().Topic, "Pending");
        Quiesce();
        var reserved = await ReserveAsync(author, item);
        _versions[reserved.Video.Id] = Version(item).Id;
        return reserved;
    }

    private readonly Dictionary<Guid, Guid> _versions = [];

    /// <summary>Every pending video created so far is made not due, so a test claims only its own videos.</summary>
    private void Quiesce() => _api.Db.Execute("""
        INSERT INTO content.video_status_checks (video_id, next_check_at)
        SELECT id, 'infinity' FROM content.videos WHERE status IN ('AwaitingUpload', 'Processing') AND provider_video_id IS NOT NULL
        ON CONFLICT (video_id) DO UPDATE SET claim_id = NULL, claimed_at = NULL, next_check_at = 'infinity'
        """);

    private void MakeDue(Guid videoId) => _api.Db.Execute(
        $"UPDATE content.video_status_checks SET claim_id = NULL, claimed_at = NULL, next_check_at = now() - interval '1 second' WHERE video_id = '{videoId}'");

    private string Video(Guid videoId, string expression) => _api.Db.Single($"SELECT {expression} FROM content.videos WHERE id = '{videoId}'");

    private string AuditCount(Guid versionId) =>
        _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = '{StatusChanged}' AND entity_id = '{versionId}'");

    private string AuditRow(Guid versionId, string expression) =>
        _api.Db.Single($"SELECT {expression} FROM audit.audit_logs WHERE action = '{StatusChanged}' AND entity_id = '{versionId}'");

    private PostgresException Refused(string sql) => Assert.Throws<PostgresException>(() => _api.Db.Execute(sql));

    private async Task<TestSessions.SignedIn> AuthorAsync()
    {
        _api.Db.Execute(
            "INSERT INTO identity.role_permissions (role_id, permission_id) " +
            $"VALUES ('{SystemRoles.AcademicAdminId}', '{Permissions.Catalog.Single(entry => entry.Code == Permissions.ContentAuthor).Id}') ON CONFLICT DO NOTHING");
        var admin = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        var granter = await TestSessions.CreateAsync(factory);
        TestClassAccess.Assign(_api.Db, admin, granter.UserId, Class6);
        return admin;
    }

    private (Guid Subject, Guid Topic) Anchors()
    {
        var subject = _api.InsertSubject(Class6, $"L3S{Random.Shared.Next(10000, 99999)}");
        var topic = _api.InsertChild("topics", "chapter_id", _api.InsertChild("chapters", "subject_id", subject));
        return (subject, topic);
    }

    private async Task<ContentItemDetailResponse> CreateAsync(TestSessions.SignedIn caller, Guid topic, string title) =>
        await ReadAsync<ContentItemDetailResponse>(
            await _api.SendAsync(HttpMethod.Post, Videos, caller, new CreateVideoRequest("Topic", topic, [new(DefaultLanguage, title, "What the lesson covers.")])),
            HttpStatusCode.Created);

    private async Task<ContentVideoUploadResponse> ReserveAsync(TestSessions.SignedIn author, ContentItemDetailResponse item)
    {
        var version = Version(item);
        var reserved = await ReadAsync<ContentVideoUploadResponse>(await _api.SendAsync(
            HttpMethod.Post, $"{Videos}/{item.Item.Id}/versions/{version.Id}/upload", author, new ReserveVideoUploadRequest(version.Version, 2_048)));
        _versions[reserved.Video.Id] = version.Id;
        return reserved;
    }

    private async Task<ContentVideoResponse> RefreshAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item) =>
        await ReadAsync<ContentVideoResponse>(await _api.SendAsync(
            HttpMethod.Post, $"{Videos}/{item.Item.Id}/versions/{Version(item).Id}/refresh", caller));

    private static ContentVersionResponse Version(ContentItemDetailResponse item) => item.Versions.Single(version => version.Number == 1);
}

using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Content;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Content;

/// <summary>
/// Own container: these tests change the AcademicAdmin role's permissions; content rows are never deleted. File storage
/// (OB-61) is a private local directory of its own under the system temp directory, removed afterwards.
/// </summary>
public sealed class ContentApiFactory : ContainersApiFactory
{
    public string StorageRoot { get; } = Path.Combine(Path.GetTempPath(), "lp-tests-storage-" + Guid.NewGuid().ToString("N"));

    /// <summary>Counts the SQL statements that read or write the content schema (test host only).</summary>
    public ContentQueryCounter ContentQueries { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("FileStorage:Provider", "Local");
        builder.UseSetting("FileStorage:Local:RootPath", StorageRoot);
        builder.ConfigureTestServices(services => services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(ContentQueries)));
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

/// <summary>Counts the SQL statements that touch the <c>content</c> schema (test host only).</summary>
public sealed class ContentQueryCounter : DbCommandInterceptor
{
    private int _count;

    public int Count => Volatile.Read(ref _count);

    public void Reset() => Interlocked.Exchange(ref _count, 0);

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Record(command);
        return base.ReaderExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Record(command);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    private void Record(DbCommand command)
    {
        if (command.CommandText.Contains("content.", StringComparison.Ordinal))
        {
            Interlocked.Increment(ref _count);
        }
    }
}

/// <summary>
/// C0 end to end through the real API: the TextNote workflow (create, draft, submit, retract, revision, one-step
/// Approve &amp; Publish, supersede, withdraw, restore, archive), reviewer ≠ author for every role (SuperAdmin
/// included), permissions, class scope (404 like a missing item), the read-access rules, version tokens, the anchor
/// publishability rule (G8), the I-12 reader, the L1 deletion reference check, rollback of refused actions (no
/// change, no audit event) and hostile input. Against a DISPOSABLE database.
/// </summary>
public sealed class ContentApiTests(ContentApiFactory factory) : IClassFixture<ContentApiFactory>
{
    private const string Items = "/api/v1/content/items";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    private string DefaultLanguage => _api.Db.Single("SELECT value #>> '{}' FROM platform.settings WHERE key = 'localization.default_language'");

    private string OtherLanguage => DefaultLanguage == "bn" ? "en" : "bn";

    // ---------------------------------------------------------------- workflow

    [Fact]
    public async Task Workflow_CreateSubmitPublish_ReviseSupersede_Withdraw_Restore()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var created = await CreateAsync(author, "Class", Class6);
        Assert.Equal("Active", created.Item.Status);
        var v1 = Assert.Single(created.Versions);
        Assert.Equal(("Draft", 1, author.UserId), (v1.State, v1.Number, v1.AuthorId));

        var submitted = await ActAsync(author, created, v1, "submit");
        Assert.Equal(DefaultLanguage, Version(submitted, 1).RequiredLanguageCode);
        var published = await ActAsync(reviewer, submitted, Version(submitted, 1), "approve-and-publish");
        Assert.Equal(Version(published, 1).Id, published.Item.PublishedVersionId);
        Assert.Equal("Approved", Assert.Single(Version(published, 1).Decisions).Kind);

        // v2 from v1; saving the draft changes its token; approval supersedes v1.
        var withV2 = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{published.Item.Id}/versions", author,
            new CreateContentVersionRequest(Version(published, 1).Id, published.Item.Version)), HttpStatusCode.Created);
        var draft2 = Version(withV2, 2);
        Assert.Equal(Version(published, 1).Id, draft2.SourceVersionId);
        var saved = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Put, $"{Items}/{withV2.Item.Id}/versions/{draft2.Id}", author,
            new SaveTextNoteDraftRequest(draft2.Version, [new(DefaultLanguage, "  Revised  ", "# Revised\n\nBody")])));
        Assert.NotEqual(draft2.Version, Version(saved, 2).Version);
        Assert.Equal("Revised", Assert.Single(Version(saved, 2).Translations!).Title);
        var second = await ActAsync(reviewer, await ActAsync(author, saved, Version(saved, 2), "submit"), null, "approve-and-publish", number: 2);
        Assert.Equal(("Superseded", "Published"), (Version(second, 1).State, Version(second, 2).State));
        Assert.Equal(Version(second, 2).Id, second.Item.PublishedVersionId);

        // Withdraw (author allowed) → nothing published; restore v1 (reviewer, not v1's author).
        var withdrawn = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{second.Item.Id}/versions/{Version(second, 2).Id}/withdraw", author,
            new WithdrawContentRequest(Version(second, 2).Version, "FactualError", "Wrong date in the second paragraph.")));
        Assert.Null(withdrawn.Item.PublishedVersionId);
        Assert.Equal(("Withdrawn", "FactualError"), (Version(withdrawn, 2).State, Version(withdrawn, 2).WithdrawalCategory));
        var restored = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{withdrawn.Item.Id}/versions/{Version(withdrawn, 1).Id}/restore", reviewer,
            new RestoreContentRequest(Version(withdrawn, 1).Version, "Version 1 was correct.")));
        Assert.Equal(Version(restored, 1).Id, restored.Item.PublishedVersionId);
        Assert.Equal(["Approved", "Restored"], Version(restored, 1).Decisions.Select(decision => decision.Kind));

        // A Withdrawn version is never restored.
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"{Items}/{restored.Item.Id}/versions/{Version(restored, 2).Id}/restore", reviewer,
            new RestoreContentRequest(Version(restored, 2).Version, "Again.")), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.RestorePublishedVersionExists);

        Assert.Equal(
            ["content.item_created", "content.version_submitted", "content.version_published", "content.version_created", "content.draft_updated",
             "content.version_submitted", "content.version_published", "content.version_withdrawn", "content.version_restored"],
            _api.Db.Column($"SELECT action FROM audit.audit_logs WHERE metadata ->> 'itemId' = '{created.Item.Id}' OR entity_id = '{created.Item.Id}' ORDER BY occurred_at, id"));
    }

    [Fact]
    public async Task Retract_IsFinal_AndRevisionRequested_NeedsANewVersion()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var item = await ActAsync(author, await CreateAsync(author, "Class", Class6), null, "submit");
        var retracted = await ActAsync(author, item, Version(item, 1), "retract");
        Assert.Equal("Retracted", Version(retracted, 1).State);
        await AssertProblemAsync(await ActRawAsync(author, retracted, Version(retracted, 1), "submit"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.InvalidTransition);
        await AssertProblemAsync(await ActRawAsync(reviewer, retracted, Version(retracted, 1), "approve-and-publish"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.InvalidTransition);

        var withV2 = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions", author,
            new CreateContentVersionRequest(Version(retracted, 1).Id, retracted.Item.Version)), HttpStatusCode.Created);
        var submitted = await ActAsync(author, withV2, Version(withV2, 2), "submit");
        var revision = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions/{Version(submitted, 2).Id}/request-revision", reviewer,
            new RequestContentRevisionRequest(Version(submitted, 2).Version, "Add an example.")));
        Assert.Equal("RevisionRequested", Version(revision, 2).State);
        Assert.Equal("Add an example.", Assert.Single(Version(revision, 2).Decisions).Text);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Put, $"{Items}/{item.Item.Id}/versions/{Version(revision, 2).Id}", author,
            new SaveTextNoteDraftRequest(Version(revision, 2).Version, [new(DefaultLanguage, "T", "B")])), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VersionNotEditable);
    }

    // ---------------------------------------------------------------- I-11: reviewer ≠ author, SuperAdmin included

    [Fact]
    public async Task SelfReview_IsRefused_ForAcademicAdminAndSuperAdmin_AndChangesNothing()
    {
        var (admin, otherAdmin) = await TwoAdminsAsync(Class6);
        var superAdmin = await TestSessions.CreateAsync(factory);

        foreach (var author in new[] { admin, superAdmin })
        {
            var item = await ActAsync(author, await CreateAsync(author, "Class", Class6), null, "submit");
            var floor = AuditFloor();
            await AssertProblemAsync(await ActRawAsync(author, item, Version(item, 1), "approve-and-publish"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.SelfReviewForbidden);
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions/{Version(item, 1).Id}/request-revision", author,
                new RequestContentRevisionRequest(Version(item, 1).Version, "Mine.")), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.SelfReviewForbidden);
            Assert.Equal("Submitted|0", _api.Db.Single(
                $"SELECT state || '|' || (SELECT count(*) FROM content.version_decisions WHERE version_id = v.id) FROM content.versions v WHERE id = '{Version(item, 1).Id}'"));
            Assert.Equal("0", AuditSince(floor));

            // Anyone else with content.review may approve: an AcademicAdmin approves the SuperAdmin's version too.
            var reviewer = author == admin ? superAdmin : otherAdmin;
            Assert.Equal("Published", Version(await ActAsync(reviewer, item, Version(item, 1), "approve-and-publish"), 1).State);
        }
    }

    [Fact]
    public async Task Restore_ByTheVersionsAuthor_IsRefused()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var item = await PublishedTwiceThenWithdrawnAsync(author, reviewer);

        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions/{Version(item, 1).Id}/restore", author,
            new RestoreContentRequest(Version(item, 1).Version, "Mine.")), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.SelfReviewForbidden);
    }

    // ---------------------------------------------------------------- permissions

    [Fact]
    public async Task WithoutContentPermissions_ReadsAndWritesAre403()
    {
        ResetPermissions();
        GrantAcademicAdmin(Permissions.AcademicManage);
        var admin = await AdminAsync(Class6);

        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}?anchorKind=Class&anchorId={Class6}", admin), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{Guid.NewGuid()}", admin), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, Items, admin, NewNote("Class", Class6)), HttpStatusCode.Forbidden, "auth.forbidden");

        // The handler's 403 is localized like the framework's (auth.forbidden.framework_title).
        var english = await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{Guid.NewGuid()}", admin, language: "en"), HttpStatusCode.Forbidden, "auth.forbidden");
        var bangla = await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{Guid.NewGuid()}", admin, language: "bn"), HttpStatusCode.Forbidden, "auth.forbidden");
        Assert.NotEqual(Title(english), Title(bangla));
    }

    [Fact]
    public async Task ReviewOnly_CanReadAndReview_ButNotAuthorOrWithdraw()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var superAdmin = await TestSessions.CreateAsync(factory);
        var item = await ActAsync(superAdmin, await CreateAsync(superAdmin, "Class", Class6), null, "submit");

        ResetPermissions();
        GrantAcademicAdmin(Permissions.ContentReview);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, Items, author, NewNote("Class", Class6)), HttpStatusCode.Forbidden, "auth.forbidden");
        var seen = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"{Items}/{item.Item.Id}", author));
        var published = await ActAsync(author, seen, Version(seen, 1), "approve-and-publish");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions/{Version(published, 1).Id}/withdraw", author,
            new WithdrawContentRequest(Version(published, 1).Version, "Other", "No.")), HttpStatusCode.Forbidden, "auth.forbidden");
    }

    [Theory]
    [InlineData(SystemRoles.Student)]
    [InlineData(SystemRoles.Marketing)]
    public async Task StudentAndMarketing_AreForbiddenOnEveryContentEndpoint_AndNothingChanges(string role)
    {
        // Real records in the state each endpoint acts on: a SuperAdmin author and an AcademicAdmin reviewer.
        var (_, reviewer) = await TwoAdminsAsync(Class6);
        var superAdmin = await TestSessions.CreateAsync(factory);
        var draft = await CreateAsync(superAdmin, "Class", Class6);
        var submitted = await ActAsync(superAdmin, await CreateAsync(superAdmin, "Class", Class6), null, "submit");
        var published = await ActAsync(reviewer, await ActAsync(superAdmin, await CreateAsync(superAdmin, "Class", Class6), null, "submit"), null, "approve-and-publish");
        var restorable = await PublishedTwiceThenWithdrawnAsync(superAdmin, reviewer); // v1 Superseded, nothing published: restorable and archivable
        Assert.Equal(("Draft", "Submitted", "Published", "Superseded"),
            (Version(draft, 1).State, Version(submitted, 1).State, Version(published, 1).State, Version(restorable, 1).State));
        var assets = $"{Items}/{draft.Item.Id}/versions/{Version(draft, 1).Id}/assets";
        var asset = await ReadAsync<ContentAssetResponse>(
            await ContentAssetTestKit.UploadAsync(factory, assets, superAdmin, ContentAssetTestKit.Pdf(64), "notes.pdf"), HttpStatusCode.Created);

        // The most each role can legitimately hold: Marketing its own permission (content permissions cannot be granted to it).
        if (role == SystemRoles.Marketing)
        {
            _api.Db.Execute($"INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{SystemRoles.MarketingId}', '{PermissionId(Permissions.MarketingManage)}') ON CONFLICT DO NOTHING");
        }

        try
        {
            var caller = await TestSessions.CreateAsync(factory, role);
            var me = await ReadAsync<MeResponse>(await _api.SendAsync(HttpMethod.Get, "/api/v1/me", caller));
            Assert.Equal(role, me.Role);
            Assert.Equal(role == SystemRoles.Marketing ? [Permissions.MarketingManage] : Array.Empty<string>(), me.Permissions);

            var calls = new (string Method, string Route, Func<Task<HttpResponseMessage>> Send)[]
            {
                ("GET", "", () => _api.SendAsync(HttpMethod.Get, $"{Items}?anchorKind=Class&anchorId={Class6}", caller)),
                ("POST", "", () => _api.SendAsync(HttpMethod.Post, Items, caller, NewNote("Class", Class6))),
                ("GET", "/{itemId:guid}", () => _api.SendAsync(HttpMethod.Get, $"{Items}/{published.Item.Id}", caller)),
                ("GET", "/{itemId:guid}/versions/{versionId:guid}", () => _api.SendAsync(HttpMethod.Get, $"{Items}/{published.Item.Id}/versions/{Version(published, 1).Id}", caller)),
                ("POST", "/{itemId:guid}/archive", () => _api.SendAsync(HttpMethod.Post, $"{Items}/{restorable.Item.Id}/archive", caller,
                    new ArchiveContentItemRequest(restorable.Item.Version))),
                ("PUT", "/{itemId:guid}/preview", () => _api.SendAsync(HttpMethod.Put, $"{Items}/{published.Item.Id}/preview", caller,
                    new SetContentPreviewRequest(true, published.Item.Version))),
                ("POST", "/{itemId:guid}/versions", () => _api.SendAsync(HttpMethod.Post, $"{Items}/{published.Item.Id}/versions", caller,
                    new CreateContentVersionRequest(Version(published, 1).Id, published.Item.Version))),
                ("PUT", "/{itemId:guid}/versions/{versionId:guid}", () => _api.SendAsync(HttpMethod.Put, $"{Items}/{draft.Item.Id}/versions/{Version(draft, 1).Id}", caller,
                    new SaveTextNoteDraftRequest(Version(draft, 1).Version, [new(DefaultLanguage, "Forbidden", "Forbidden body")]))),
                ("POST", "/{itemId:guid}/versions/{versionId:guid}/submit", () => ActRawAsync(caller, draft, Version(draft, 1), "submit")),
                ("POST", "/{itemId:guid}/versions/{versionId:guid}/retract", () => ActRawAsync(caller, submitted, Version(submitted, 1), "retract")),
                ("POST", "/{itemId:guid}/versions/{versionId:guid}/request-revision", () => _api.SendAsync(HttpMethod.Post,
                    $"{Items}/{submitted.Item.Id}/versions/{Version(submitted, 1).Id}/request-revision", caller,
                    new RequestContentRevisionRequest(Version(submitted, 1).Version, "Forbidden."))),
                ("POST", "/{itemId:guid}/versions/{versionId:guid}/approve-and-publish", () => ActRawAsync(caller, submitted, Version(submitted, 1), "approve-and-publish")),
                ("POST", "/{itemId:guid}/versions/{versionId:guid}/withdraw", () => _api.SendAsync(HttpMethod.Post,
                    $"{Items}/{published.Item.Id}/versions/{Version(published, 1).Id}/withdraw", caller,
                    new WithdrawContentRequest(Version(published, 1).Version, "Other", "Forbidden."))),
                ("POST", "/{itemId:guid}/versions/{versionId:guid}/restore", () => _api.SendAsync(HttpMethod.Post,
                    $"{Items}/{restorable.Item.Id}/versions/{Version(restorable, 1).Id}/restore", caller,
                    new RestoreContentRequest(Version(restorable, 1).Version, "Forbidden."))),
                ("POST", "/{itemId:guid}/versions/{versionId:guid}/archive", () => ActRawAsync(caller, draft, Version(draft, 1), "archive")),
                ("POST", "/{itemId:guid}/versions/{versionId:guid}/assets", () => ContentAssetTestKit.UploadAsync(factory, assets, caller, ContentAssetTestKit.Pdf(64), "forbidden.pdf")),
                ("GET", "/{itemId:guid}/versions/{versionId:guid}/assets", () => _api.SendAsync(HttpMethod.Get, assets, caller)),
                ("GET", "/{itemId:guid}/versions/{versionId:guid}/assets/{assetId:guid}", () => _api.SendAsync(HttpMethod.Get, $"{assets}/{asset.Id}", caller)),
                ("DELETE", "/{itemId:guid}/versions/{versionId:guid}/assets/{assetId:guid}", () => _api.SendAsync(HttpMethod.Delete, $"{assets}/{asset.Id}", caller)),
            };

            // Every content endpoint the API maps is exercised, each exactly once (14 C0 endpoints, 4 OB-61 asset endpoints,
            // the C.2 preview designation).
            Assert.Equal(19, calls.Length);
            Assert.Equal(MappedContentEndpoints(), calls.Select(call => $"{call.Method} {ContentRoute}{call.Route}").Order(StringComparer.Ordinal));

            var before = ContentSnapshot();
            var audit = AuditCount();
            foreach (var call in calls)
            {
                using var response = await call.Send();
                Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{role}: {call.Method} {call.Route} answered {(int)response.StatusCode}");
                await AssertProblemAsync(response, HttpStatusCode.Forbidden, "auth.forbidden");
            }

            Assert.Equal(before, ContentSnapshot());
            Assert.Equal(audit, AuditCount());
        }
        finally
        {
            _api.Db.Execute($"DELETE FROM identity.role_permissions WHERE role_id = '{SystemRoles.MarketingId}'");
        }
    }

    // ---------------------------------------------------------------- class scope

    [Fact]
    public async Task OutsideTheClassScope_EverythingIs404_LikeAMissingItem_AndNothingChanges()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var superAdmin = await TestSessions.CreateAsync(factory);
        var foreign = await ActAsync(superAdmin, await CreateAsync(superAdmin, "Class", Class9), null, "submit");
        var version = Version(foreign, 1);
        var floor = AuditFloor();

        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, Items, author, NewNote("Class", Class9)), HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}?anchorKind=Class&anchorId={Class9}", author), HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
        var missing = await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{Guid.NewGuid()}", author), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        var hidden = await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{foreign.Item.Id}", author), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        Assert.Equal(WithoutTrace(missing), WithoutTrace(hidden));
        foreach (var operation in new[] { "approve-and-publish", "retract", "archive", "submit" })
        {
            await AssertProblemAsync(await ActRawAsync(author, foreign, version, operation), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        }

        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"{Items}/{foreign.Item.Id}/versions/{version.Id}/request-revision", author,
            new RequestContentRevisionRequest(version.Version, "No.")), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        Assert.Equal("Submitted", _api.Db.Single($"SELECT state FROM content.versions WHERE id = '{version.Id}'"));
        Assert.Equal("0", AuditSince(floor));
    }

    // ---------------------------------------------------------------- read access (C0 §6)

    [Fact]
    public async Task ReadRules_DraftOnlyForItsAuthor_SubmittedForAll_RetractedForReviewersAndTheAuthor()
    {
        var (author, colleague) = await TwoAdminsAsync(Class6);
        var superAdmin = await TestSessions.CreateAsync(factory);
        var draft = await CreateAsync(author, "Class", Class6);

        // A Draft: the author and SuperAdmin see it; another AcademicAdmin (even a reviewer) gets 404 and no list entry.
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{draft.Item.Id}", colleague), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        Assert.DoesNotContain(draft.Item.Id, (await ListAsync(colleague, "Class", Class6)).Items.Select(item => item.Id));
        Assert.Contains(draft.Item.Id, (await ListAsync(author, "Class", Class6)).Items.Select(item => item.Id));
        Assert.Equal("Draft", Version(await GetAsync(superAdmin, draft.Item.Id), 1).State);
        await AssertProblemAsync(await ActRawAsync(colleague, draft, Version(draft, 1), "approve-and-publish"), HttpStatusCode.NotFound, ContentErrorCodes.VersionNotFound);

        // Submitted: visible to every content role.
        var submitted = await ActAsync(author, draft, Version(draft, 1), "submit");
        Assert.Equal("Submitted", Version(await GetAsync(colleague, draft.Item.Id), 1).State);

        // Retracted: reviewers and the author; a colleague without content.review no longer sees it.
        var retracted = await ActAsync(author, submitted, Version(submitted, 1), "retract");
        Assert.Equal("Retracted", Version(await GetAsync(colleague, draft.Item.Id), 1).State);
        _api.Db.Execute($"DELETE FROM identity.role_permissions WHERE role_id = '{SystemRoles.AcademicAdminId}' AND permission_id = '{PermissionId(Permissions.ContentReview)}'");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{draft.Item.Id}", colleague), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        Assert.DoesNotContain(draft.Item.Id, (await ListAsync(colleague, "Class", Class6)).Items.Select(item => item.Id));
        Assert.Equal("Retracted", Version(await GetAsync(author, retracted.Item.Id), 1).State);

        // An archived Draft is the author's only; an archived Retracted version is visible to reviewers again.
        var archived = await CreateAsync(author, "Class", Class6);
        await ActAsync(author, archived, Version(archived, 1), "archive");
        GrantAcademicAdmin(Permissions.ContentReview);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{archived.Item.Id}", colleague), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
    }

    [Fact]
    public async Task List_PagesAndCountsOnlyVisibleItems()
    {
        var (author, colleague) = await TwoAdminsAsync(Class6);
        var subject = PublishedSubject(Class6);
        var drafts = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            drafts.Add((await CreateAsync(author, "Subject", subject)).Item.Id);
        }

        var submitted = await ActAsync(author, await CreateAsync(author, "Subject", subject), null, "submit");

        var authorPage = await ReadAsync<PagedResponse<ContentItemSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, $"{Items}?anchorKind=Subject&anchorId={subject}&pageSize=2", author));
        Assert.Equal(4, authorPage.TotalCount);
        Assert.Equal(2, authorPage.Items.Count);
        var colleagueList = await ListAsync(colleague, "Subject", subject);
        Assert.Equal([submitted.Item.Id], colleagueList.Items.Select(item => item.Id));
        Assert.Equal(1, colleagueList.TotalCount);
        Assert.Equal("Title", colleagueList.Items[0].Title);
    }

    // ---------------------------------------------------------------- tokens and rules

    [Fact]
    public async Task StaleTokens_Are409_IncludingASecondSaveWithTheSameDraftToken()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var item = await CreateAsync(author, "Class", Class6);
        var draft = Version(item, 1);
        var path = $"{Items}/{item.Item.Id}/versions/{draft.Id}";

        await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Put, path, author, new SaveTextNoteDraftRequest(draft.Version, [new(DefaultLanguage, "One", "Body one")])));
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Put, path, author, new SaveTextNoteDraftRequest(draft.Version, [new(DefaultLanguage, "Two", "Body two")])),
            HttpStatusCode.Conflict, ContentErrorCodes.VersionConflict);
        Assert.Equal("One", _api.Db.Single($"SELECT title FROM content.text_note_translations WHERE version_id = '{draft.Id}'"));
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"{path}/submit", author, new ContentVersionActionRequest(draft.Version)), HttpStatusCode.Conflict, ContentErrorCodes.VersionConflict);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/archive", author, new ArchiveContentItemRequest("123")),
            HttpStatusCode.Conflict, ContentErrorCodes.VersionConflict);
    }

    [Fact]
    public async Task Submit_WithoutTheDefaultLanguage_Is422_AndOnlyTheAuthorMaySubmit()
    {
        var (author, colleague) = await TwoAdminsAsync(Class6);
        var item = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, Items, author,
            new CreateTextNoteRequest("Class", Class6, [new(OtherLanguage, "Only other", "Body")])), HttpStatusCode.Created);

        await AssertProblemAsync(await ActRawAsync(author, item, Version(item, 1), "submit"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.TranslationRequiredLanguage);

        var withDefault = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Put, $"{Items}/{item.Item.Id}/versions/{Version(item, 1).Id}", author,
            new SaveTextNoteDraftRequest(Version(item, 1).Version, [new(OtherLanguage, "Other", "Body"), new(DefaultLanguage, "Default", "Body")])));
        var submitted = await ActAsync(author, withDefault, Version(withDefault, 1), "submit");
        Assert.Equal(2, Version(submitted, 1).Translations!.Count);
        await AssertProblemAsync(await ActRawAsync(colleague, submitted, Version(submitted, 1), "retract"), HttpStatusCode.Forbidden, ContentErrorCodes.AuthorOnly);
    }

    [Fact]
    public async Task Publish_NeedsThePublishedAnchorChain_AndTheReaderHidesContentWhenTheAnchorIsUnpublished()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var subject = _api.InsertSubject(Class6, $"C0P{Random.Shared.Next(10000, 99999)}");
        var chapter = _api.InsertChild("chapters", "subject_id", subject);
        var item = await ActAsync(author, await CreateAsync(author, "Chapter", chapter), null, "submit");
        var floor = AuditFloor();

        // The chapter is a Draft: refused, nothing changes, no audit event.
        await AssertProblemAsync(await ActRawAsync(reviewer, item, Version(item, 1), "approve-and-publish"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.AnchorNotPublished);
        Assert.Equal("Submitted|0", _api.Db.Single($"SELECT state || '|' || (SELECT count(*) FROM content.version_decisions WHERE version_id = v.id) FROM content.versions v WHERE id = '{Version(item, 1).Id}'"));
        Assert.Equal("0", AuditSince(floor));

        // The chapter published but its subject not: still refused (ancestor rule).
        Publish("chapters", chapter);
        await AssertProblemAsync(await ActRawAsync(reviewer, item, Version(item, 1), "approve-and-publish"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.AnchorNotPublished);
        Publish("subjects", subject);
        var published = await ActAsync(reviewer, item, Version(item, 1), "approve-and-publish");

        Assert.NotNull(await VisiblePublishedAsync(published.Item.Id));
        _api.Db.Execute($"UPDATE academic.subjects SET status = 'Draft', published_at = NULL WHERE id = '{subject}'");
        Assert.Null(await VisiblePublishedAsync(published.Item.Id));
    }

    [Fact]
    public async Task PublishAndRestore_UnderARetiredEdition_Are422EditionNotActive_AndChangeNothing()
    {
        // An isolated test edition with its own Published subject in Class 6; the seeded edition is never changed.
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var edition = InsertTestEdition();
        var subject = InsertSubjectIn(edition, Class6, $"C0E{Random.Shared.Next(10000, 99999)}");
        Publish("subjects", subject);

        // While the edition is Active: v1 published, v2 published (v1 Superseded, so restorable later), v3 submitted.
        var first = await ActAsync(reviewer, await ActAsync(author, await CreateAsync(author, "Subject", subject), null, "submit"), null, "approve-and-publish");
        var withV2 = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{first.Item.Id}/versions", author,
            new CreateContentVersionRequest(Version(first, 1).Id, first.Item.Version)), HttpStatusCode.Created);
        var second = await ActAsync(reviewer, await ActAsync(author, withV2, Version(withV2, 2), "submit"), null, "approve-and-publish", number: 2);
        var withV3 = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{second.Item.Id}/versions", author,
            new CreateContentVersionRequest(Version(second, 2).Id, second.Item.Version)), HttpStatusCode.Created);
        var item = await ActAsync(author, withV3, Version(withV3, 3), "submit");
        Assert.Equal(("Superseded", "Published", "Submitted"), (Version(item, 1).State, Version(item, 2).State, Version(item, 3).State));
        Assert.NotNull(await VisiblePublishedAsync(item.Item.Id));

        // Retire the test edition: the published-content reader hides the item.
        _api.Db.Execute($"UPDATE academic.curriculum_editions SET status = 'Retired' WHERE id = '{edition}'");
        Assert.Null(await VisiblePublishedAsync(item.Item.Id));

        // 1. Approve & Publish of v3 is refused; nothing changes and nothing is audited.
        var before = ContentSnapshot();
        var audit = AuditCount();
        await AssertProblemAsync(await ActRawAsync(reviewer, item, Version(item, 3), "approve-and-publish"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.AnchorEditionNotActive);
        Assert.Equal(before, ContentSnapshot());
        Assert.Equal(audit, AuditCount());
        var afterPublish = await GetAsync(reviewer, item.Item.Id);
        Assert.Equal(("Superseded", "Published", "Submitted"), (Version(afterPublish, 1).State, Version(afterPublish, 2).State, Version(afterPublish, 3).State));
        Assert.Equal(Version(afterPublish, 2).Id, afterPublish.Item.PublishedVersionId);

        // Withdrawing the published v2 is allowed (a withdrawal never needs a publishable anchor): nothing is published.
        var withdrawn = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post,
            $"{Items}/{item.Item.Id}/versions/{Version(afterPublish, 2).Id}/withdraw", author,
            new WithdrawContentRequest(Version(afterPublish, 2).Version, "Other", "The edition was retired.")));
        Assert.Null(withdrawn.Item.PublishedVersionId);
        Assert.Equal("Withdrawn", Version(withdrawn, 2).State);

        // 2. Restoring the Superseded v1 (by a reviewer who is not its author) is refused the same way.
        before = ContentSnapshot();
        audit = AuditCount();
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions/{Version(withdrawn, 1).Id}/restore", reviewer,
            new RestoreContentRequest(Version(withdrawn, 1).Version, "Version 1 was correct.")), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.AnchorEditionNotActive);
        Assert.Equal(before, ContentSnapshot());
        Assert.Equal(audit, AuditCount());
        var afterRestore = await GetAsync(reviewer, item.Item.Id);
        Assert.Null(afterRestore.Item.PublishedVersionId);
        Assert.Equal(("Superseded", "Withdrawn", "Submitted"), (Version(afterRestore, 1).State, Version(afterRestore, 2).State, Version(afterRestore, 3).State));
        Assert.Equal(["Approved"], Version(afterRestore, 1).Decisions.Select(decision => decision.Kind));
        Assert.Null(await VisiblePublishedAsync(item.Item.Id));
    }

    [Fact]
    public async Task L1Delete_OfAnAnchorWithContent_IsRefused()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        GrantAcademicAdmin(Permissions.AcademicManage);
        var subject = _api.InsertSubject(Class6, $"C0D{Random.Shared.Next(10000, 99999)}");
        await CreateAsync(author, "Subject", subject);
        var version = _api.Db.Single($"SELECT xmin::text FROM academic.subjects WHERE id = '{subject}'");

        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Delete, $"/api/v1/academic/subjects/{subject}?version={version}", author),
            HttpStatusCode.UnprocessableEntity, "academic.node.referenced");
        Assert.Equal("false", _api.Db.Single($"SELECT is_deleted::text FROM academic.subjects WHERE id = '{subject}'"));
    }

    [Fact]
    public async Task ArchiveItem_NeedsNoOpenOrPublishedVersion_AndIsFinal()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var item = await CreateAsync(author, "Class", Class6);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/archive", author, new ArchiveContentItemRequest(item.Item.Version)),
            HttpStatusCode.UnprocessableEntity, ContentErrorCodes.ItemHasOpenVersion);

        // Only the author archives the Draft.
        await AssertProblemAsync(await ActRawAsync(reviewer, item, Version(item, 1), "archive"), HttpStatusCode.NotFound, ContentErrorCodes.VersionNotFound);
        var draftArchived = await ActAsync(author, item, Version(item, 1), "archive");

        // Now only the author can see the item (its one version was a Draft): for anyone else it does not exist.
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/archive", reviewer, new ArchiveContentItemRequest(draftArchived.Item.Version)),
            HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        var archived = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/archive", author, new ArchiveContentItemRequest(draftArchived.Item.Version)));
        Assert.Equal("Archived", archived.Item.Status);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions", author,
            new CreateContentVersionRequest(Version(archived, 1).Id, archived.Item.Version)), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.ItemArchived);

        var published = await ActAsync(reviewer, await ActAsync(author, await CreateAsync(author, "Class", Class6), null, "submit"), null, "approve-and-publish");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"{Items}/{published.Item.Id}/archive", reviewer, new ArchiveContentItemRequest(published.Item.Version)),
            HttpStatusCode.UnprocessableEntity, ContentErrorCodes.ItemHasPublishedVersion);
    }

    // ---------------------------------------------------------------- concurrency

    [Fact]
    public async Task Concurrent_RetractAndApprove_ExactlyOneWins_AndTheRowsAgree()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        for (var round = 0; round < 5; round++)
        {
            var item = await ActAsync(author, await CreateAsync(author, "Class", Class6), null, "submit");
            var version = Version(item, 1);

            var responses = await Task.WhenAll(ActRawAsync(author, item, version, "retract"), ActRawAsync(reviewer, item, version, "approve-and-publish"));

            Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
            Assert.All(responses.Where(response => response.StatusCode != HttpStatusCode.OK), response => Assert.Equal(HttpStatusCode.Conflict, response.StatusCode));
            var state = _api.Db.Single(
                $"SELECT v.state || '|' || coalesce(i.published_version_id::text, '-') || '|' || (SELECT count(*) FROM content.version_decisions d WHERE d.version_id = v.id) " +
                $"FROM content.versions v JOIN content.items i ON i.id = v.item_id WHERE v.id = '{version.Id}'");
            Assert.Contains(state, new[] { "Retracted|-|0", $"Published|{version.Id}|1" });
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    /// <summary>
    /// L1 soft delete against content creation on the same anchor (review of 2026-11-30). A separate connection holds the
    /// class lock both paths take first; the requests are started one after the other and each is seen waiting on that
    /// lock (<see cref="AcademicTestClient.WaitForLockWaiterAsync"/>), so PostgreSQL's lock queue decides the order, not
    /// timing. Whichever wins, no content is left on a deleted anchor.
    /// </summary>
    [Theory]
    [InlineData("Subject", true)]
    [InlineData("Subject", false)]
    [InlineData("Chapter", true)]
    [InlineData("Chapter", false)]
    [InlineData("Topic", true)]
    [InlineData("Topic", false)]
    [InlineData("Subtopic", true)]
    [InlineData("Subtopic", false)]
    public async Task Concurrent_L1DeleteAndContentCreate_TheLockOrderDecides_AndNoContentIsLeftOnADeletedAnchor(string kind, bool createFirst)
    {
        var timeout = TimeSpan.FromSeconds(30);
        var (author, _) = await TwoAdminsAsync(Class6);
        GrantAcademicAdmin(Permissions.AcademicManage);
        var anchor = NewDraftAnchor(kind);
        var table = $"{kind.ToLowerInvariant()}s";
        var column = $"{kind.ToLowerInvariant()}_id";
        var version = _api.Db.Single($"SELECT xmin::text FROM academic.{table} WHERE id = '{anchor}'");
        var itemsBefore = int.Parse(_api.Db.Single("SELECT count(*) FROM content.items"));
        var createdBefore = int.Parse(AuditActions("content.item_created"));
        var deletedBefore = int.Parse(AuditActions("academic.node_deleted"));

        Task<HttpResponseMessage> StartCreate() => _api.SendAsync(HttpMethod.Post, Items, author, NewNote(kind, anchor));
        Task<HttpResponseMessage> StartDelete() => _api.SendAsync(HttpMethod.Delete, $"/api/v1/academic/{table}/{anchor}?version={version}", author);

        // This test owns every request it starts: each one is awaited (bounded) and its response disposed on every path, after
        // the assertions on the success path. A request still running after the bound fails the test; on a failure path the
        // original failure is kept and reported together with it.
        var started = new List<Task<HttpResponseMessage>>();
        try
        {
            await RaceAsync();
        }
        catch (Exception failure)
        {
            if (await FinishAndDisposeAsync(started, timeout) is > 0 and var running)
            {
                throw new AggregateException(failure, StillRunning(running, timeout));
            }

            throw;
        }

        if (await FinishAndDisposeAsync(started, timeout) is > 0 and var stillRunning)
        {
            throw StillRunning(stillRunning, timeout);
        }

        async Task RaceAsync()
        {
            await using (var holder = new NpgsqlConnection(factory.PostgresConnectionString))
            {
                await holder.OpenAsync();
                var holding = await holder.BeginTransactionAsync();
                try
                {
                    await using (var command = new NpgsqlCommand(TestAdvisoryLocks.Class(Class6), holder, holding))
                    {
                        await command.ExecuteNonQueryAsync();
                    }

                    started.Add(createFirst ? StartCreate() : StartDelete());
                    await _api.WaitForLockWaiterAsync("academic.classes", timeout, minimum: 1);
                    started.Add(createFirst ? StartDelete() : StartCreate());
                    await _api.WaitForLockWaiterAsync("academic.classes", timeout, minimum: 2);
                    Assert.All(started, request => Assert.False(request.IsCompleted, "Both requests must wait for the class lock."));

                    await holding.CommitAsync();
                }
                finally
                {
                    // Releases the class lock on every path (an uncommitted holder is rolled back).
                    await holding.DisposeAsync();
                }
            }

            // The lock is released: both requests must finish within the bound. The delay is only that bound; it never
            // orders the requests.
            var both = Task.WhenAll(started);
            Assert.True(await Task.WhenAny(both, Task.Delay(timeout)) == both, $"The two requests did not finish within {timeout} of the lock's release.");
            var first = await started[0];
            var second = await started[1];
            var (createResponse, deleteResponse) = createFirst ? (first, second) : (second, first);
            await AssertRaceOutcomeAsync(createResponse, deleteResponse);
        }

        async Task AssertRaceOutcomeAsync(HttpResponseMessage createResponse, HttpResponseMessage deleteResponse)
        {
            var referencing = _api.Db.Single($"SELECT count(*) FROM content.items WHERE {column} = '{anchor}'");
            var isDeleted = _api.Db.Single($"SELECT is_deleted::text FROM academic.{table} WHERE id = '{anchor}'");
            var nodeDeletedEvents = _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'academic.node_deleted' AND entity_id = '{anchor}'");

            if (createFirst)
            {
                Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
                await AssertProblemAsync(deleteResponse, HttpStatusCode.UnprocessableEntity, "academic.node.referenced");
                Assert.Equal(("false", "1", "0"), (isDeleted, referencing, nodeDeletedEvents));
                Assert.Equal("1", _api.Db.Single(
                    $"SELECT count(*) FROM audit.audit_logs WHERE action = 'content.item_created' AND entity_id IN (SELECT id::text FROM content.items WHERE {column} = '{anchor}')"));
            }
            else
            {
                Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
                await AssertProblemAsync(createResponse, HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
                Assert.Equal(("true", "0", "1"), (isDeleted, referencing, nodeDeletedEvents));
            }

            // Exactly one of the two operations took effect, once.
            var expectedNewItems = createFirst ? 1 : 0;
            Assert.Equal(itemsBefore + expectedNewItems, int.Parse(_api.Db.Single("SELECT count(*) FROM content.items")));
            Assert.Equal(createdBefore + expectedNewItems, int.Parse(AuditActions("content.item_created")));
            Assert.Equal(deletedBefore + (createFirst ? 0 : 1), int.Parse(AuditActions("academic.node_deleted")));

            // The invariant, over every item: its anchor and every ancestor exist and are not soft-deleted.
            Assert.Equal("0", _api.Db.Single(
                "SELECT count(*) FROM content.items i " +
                "WHERE content.anchor_class_id(i.anchor_kind, i.subject_id, i.chapter_id, i.topic_id, i.subtopic_id, i.class_id) IS DISTINCT FROM i.class_id"));
        }
    }

    /// <summary>
    /// Waits, up to <paramref name="timeout"/>, for every started request and disposes each response it produced. Never
    /// throws (a failed request has no response to dispose). Returns how many requests are still running after the bound.
    /// </summary>
    private static async Task<int> FinishAndDisposeAsync(IReadOnlyList<Task<HttpResponseMessage>> requests, TimeSpan timeout)
    {
        var all = Task.WhenAll(requests);
        await Task.WhenAny(all, Task.Delay(timeout));
        if (all.IsFaulted)
        {
            _ = all.Exception; // observed: the failure itself is asserted (or reported) by the test
        }

        var running = 0;
        foreach (var request in requests)
        {
            if (request.IsCompletedSuccessfully)
            {
                (await request).Dispose();
            }
            else if (!request.IsCompleted)
            {
                running++;
            }
        }

        return running;
    }

    private static TimeoutException StillRunning(int running, TimeSpan timeout) =>
        new($"{running} request(s) were still running {timeout} after the class lock was released; they would run into the next test.");

    [Fact]
    public async Task Concurrent_ArchiveItemAndCreateVersion_NeverLeaveAnOpenVersionOnAnArchivedItem()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        for (var round = 0; round < 5; round++)
        {
            var created = await CreateAsync(author, "Class", Class6);
            var item = await ActAsync(author, created, Version(created, 1), "archive");

            var responses = await Task.WhenAll(
                _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/archive", author, new ArchiveContentItemRequest(item.Item.Version)),
                _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions", author, new CreateContentVersionRequest(Version(item, 1).Id, item.Item.Version)));

            Assert.Equal(1, responses.Count(response => response.IsSuccessStatusCode));
            Assert.All(responses.Where(response => !response.IsSuccessStatusCode), response => Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode));
            Assert.Equal("0", _api.Db.Single(
                $"SELECT count(*) FROM content.items i JOIN content.versions v ON v.item_id = i.id WHERE i.id = '{item.Item.Id}' AND i.status = 'Archived' AND v.state IN ('Draft', 'Submitted', 'Published')"));
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    // ---------------------------------------------------------------- hostile and invalid input

    [Theory]
    [InlineData("""{"anchorKind":"0","anchorId":"00000000-0000-7000-8000-000000001006","translations":[{"languageCode":"bn","title":"T","body":"B"}]}""")]
    [InlineData("""{"anchorKind":"Class","anchorId":"00000000-0000-7000-8000-000000001006","translations":[]}""")]
    [InlineData("""{"anchorKind":"Class","anchorId":"00000000-0000-7000-8000-000000001006","translations":[{"languageCode":"xx","title":"T","body":"B"}]}""")]
    [InlineData("""{"anchorKind":"Class","anchorId":"00000000-0000-7000-8000-000000001006","translations":[{"languageCode":"bn","title":" \t\n","body":"B"}]}""")]
    [InlineData("""{"anchorKind":"Class","anchorId":"00000000-0000-7000-8000-000000001006","translations":[{"languageCode":"bn","title":"T","body":"   "}]}""")]
    [InlineData("""{"anchorKind":"Class","anchorId":"00000000-0000-7000-8000-000000001006","translations":[{"languageCode":"bn","title":"T","body":"B"},{"languageCode":"bn","title":"T","body":"B"}]}""")]
    public async Task Create_InvalidInput_Is400(string json)
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        Assert.Equal(Class6, new Guid("00000000-0000-7000-8000-000000001006"));

        using var response = await _api.SendRawAsync(HttpMethod.Post, Items, author, json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>
    /// C0 follow-up: an unknown JSON field (an id the server takes from the route or the session, a state, a nested
    /// translation id) makes every content write body unreadable (400 validation.failed), even with valid tokens that
    /// would otherwise succeed, and nothing changes.
    /// </summary>
    [Fact]
    public async Task Writes_WithAnUnknownJsonField_Are400ValidationFailed_AndChangeNothing()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var item = await CreateAsync(author, "Class", Class6);
        var v1 = Version(item, 1);
        var itemPath = $"{Items}/{item.Item.Id}";
        var versionPath = $"{itemPath}/versions/{v1.Id}";
        var translation = $$"""{"languageCode":"{{DefaultLanguage}}","title":"T","body":"B"}""";
        var stranger = Guid.NewGuid();
        var before = JsonSerializer.Serialize(await GetAsync(author, item.Item.Id));
        var itemCount = _api.Db.Single("SELECT count(*)::text FROM content.items");
        var auditCount = _api.Db.Single("SELECT count(*)::text FROM audit.audit_logs");

        var writes = new (TestSessions.SignedIn Caller, HttpMethod Method, string Path, string Json)[]
        {
            (author, HttpMethod.Post, Items, $$"""{"anchorKind":"Class","anchorId":"{{Class6}}","translations":[{{translation}}],"authorId":"{{stranger}}"}"""),
            (author, HttpMethod.Put, versionPath, $$"""{"version":"{{v1.Version}}","translations":[{{translation}}],"versionId":"{{stranger}}"}"""),
            (author, HttpMethod.Put, versionPath, $$"""{"version":"{{v1.Version}}","translations":[{"languageCode":"{{DefaultLanguage}}","title":"T","body":"B","id":"{{stranger}}"}]}"""),
            (author, HttpMethod.Post, $"{itemPath}/versions", $$"""{"sourceVersionId":"{{v1.Id}}","version":"{{item.Item.Version}}","authorId":"{{stranger}}"}"""),
            (author, HttpMethod.Post, $"{versionPath}/submit", $$"""{"version":"{{v1.Version}}","state":"Published"}"""),
            (author, HttpMethod.Post, $"{versionPath}/retract", $$"""{"version":"{{v1.Version}}","itemId":"{{stranger}}"}"""),
            (reviewer, HttpMethod.Post, $"{versionPath}/request-revision", $$"""{"version":"{{v1.Version}}","comment":"C","itemId":"{{stranger}}"}"""),
            (reviewer, HttpMethod.Post, $"{versionPath}/approve-and-publish", $$"""{"version":"{{v1.Version}}","reviewerId":"{{stranger}}"}"""),
            (author, HttpMethod.Post, $"{versionPath}/withdraw", $$"""{"version":"{{v1.Version}}","category":"Other","reason":"R","versionId":"{{stranger}}"}"""),
            (reviewer, HttpMethod.Post, $"{versionPath}/restore", $$"""{"version":"{{v1.Version}}","reason":"R","authorId":"{{stranger}}"}"""),
            (author, HttpMethod.Post, $"{versionPath}/archive", $$"""{"version":"{{v1.Version}}","status":"Archived"}"""),
            (author, HttpMethod.Post, $"{itemPath}/archive", $$"""{"version":"{{item.Item.Version}}","status":"Archived"}"""),
        };

        foreach (var (caller, method, path, json) in writes)
        {
            var problem = await AssertProblemAsync(await _api.SendRawAsync(method, path, caller, json), HttpStatusCode.BadRequest, ErrorCodes.ValidationFailed);
            Assert.DoesNotContain("JsonException", problem, StringComparison.Ordinal);
        }

        Assert.Equal(before, JsonSerializer.Serialize(await GetAsync(author, item.Item.Id)));
        Assert.Equal(itemCount, _api.Db.Single("SELECT count(*)::text FROM content.items"));
        Assert.Equal(auditCount, _api.Db.Single("SELECT count(*)::text FROM audit.audit_logs"));

        // Positive control: the same submit with exactly the declared fields succeeds.
        Assert.Equal("Submitted", Version(await ActAsync(author, item, v1, "submit"), 1).State);
    }

    [Fact]
    public async Task HostileMarkdown_IsStoredAsText_AndOversizedBodiesAre400()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        const string hostile = "<script>alert(1)</script>\n[x](javascript:alert(1))\n<img src=x onerror=alert(1)>";
        var item = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, Items, author,
            new CreateTextNoteRequest("Class", Class6, [new(DefaultLanguage, "<b>Title</b>", hostile)])), HttpStatusCode.Created);

        // The API stores and returns the text unchanged (the admin preview renders it safely; nothing is HTML here).
        Assert.Equal(hostile, Assert.Single(Version(item, 1).Translations!).Body);
        using var tooLong = await _api.SendAsync(HttpMethod.Post, Items, author,
            new CreateTextNoteRequest("Class", Class6, [new(DefaultLanguage, "T", new string('a', 50_001))]));
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        using var badCategory = await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions/{Version(item, 1).Id}/withdraw", author,
            new WithdrawContentRequest(Version(item, 1).Version, "3", "Reason"));
        Assert.Equal(HttpStatusCode.BadRequest, badCategory.StatusCode);
    }

    [Fact]
    public void EveryContentErrorCode_HasATitleAndDetail_InBanglaAndEnglish()
    {
        var resources = new System.Resources.ResourceManager("LearningPlatform.API.Resources.ErrorMessages", typeof(Program).Assembly);
        var codes = typeof(ContentErrorCodes).GetFields().Select(field => (string)field.GetValue(null)!).Where(code => code.StartsWith("content.", StringComparison.Ordinal)).ToArray();
        foreach (var culture in new[] { "en", "bn" }.Select(System.Globalization.CultureInfo.GetCultureInfo))
        {
            foreach (var key in codes.SelectMany(code => new[] { $"{code}.title", $"{code}.detail" }))
            {
                var text = resources.GetString(key, culture);
                Assert.False(string.IsNullOrWhiteSpace(text), $"{culture.Name}: {key}");
            }
        }

        // The Bangla texts are not the English ones.
        Assert.NotEqual(resources.GetString("content.review.self_review_forbidden.detail", System.Globalization.CultureInfo.GetCultureInfo("en")),
            resources.GetString("content.review.self_review_forbidden.detail", System.Globalization.CultureInfo.GetCultureInfo("bn")));
    }

    [Fact]
    public async Task Writes_NeedTheAntiforgeryToken_AndAnAllowedOrigin()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        using var client = factory.CreateClient(new() { BaseAddress = TestFrontend.BaseAddress });
        var before = _api.Db.Single("SELECT count(*) FROM content.items");

        using (var noCsrf = new HttpRequestMessage(HttpMethod.Post, Items) { Content = System.Net.Http.Json.JsonContent.Create(NewNote("Class", Class6)) })
        {
            noCsrf.Headers.Add("Origin", TestFrontend.Origin);
            noCsrf.Headers.Add("Cookie", author.Cookie);
            await AssertProblemAsync(await client.SendAsync(noCsrf), HttpStatusCode.Forbidden, "auth.csrf_invalid");
        }

        var csrf = await TestFrontend.FetchCsrfAsync(client, author.Cookie);
        using (var foreign = new HttpRequestMessage(HttpMethod.Post, Items) { Content = System.Net.Http.Json.JsonContent.Create(NewNote("Class", Class6)) })
        {
            foreign.Headers.Add("Origin", "https://evil.example");
            foreign.Headers.Add("Cookie", $"{author.Cookie}; {csrf.Cookie}");
            foreign.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
            await AssertProblemAsync(await client.SendAsync(foreign), HttpStatusCode.Forbidden, "auth.origin_invalid");
        }

        Assert.Equal(before, _api.Db.Single("SELECT count(*) FROM content.items"));
    }

    [Fact]
    public async Task Responses_AreNeverCached()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var created = await CreateAsync(author, "Class", Class6);
        using var response = await _api.SendAsync(HttpMethod.Get, $"{Items}/{created.Item.Id}", author);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    // ---------------------------------------------------------------- version text on demand (C0 read path)

    /// <summary>
    /// An item response carries every visible version's metadata and languages, but the full text only for the open
    /// (Draft or Submitted) and the Published version; any other version's text comes from GET …/versions/{versionId}.
    /// The write responses follow the same rule, and the item's title is unchanged.
    /// </summary>
    [Fact]
    public async Task ItemDetail_CarriesTextOnlyForTheOpenAndPublishedVersions_AndTheVersionEndpointServesTheRest()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var created = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, Items, author,
            new CreateTextNoteRequest("Class", Class6, [new(DefaultLanguage, "V1 title", "V1 body"), new(OtherLanguage, "V1 other", "V1 other body")])),
            HttpStatusCode.Created);
        var first = await ActAsync(reviewer, await ActAsync(author, created, null, "submit"), null, "approve-and-publish");
        var withV2 = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{first.Item.Id}/versions", author,
            new CreateContentVersionRequest(Version(first, 1).Id, first.Item.Version)), HttpStatusCode.Created);
        var saved = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Put, $"{Items}/{first.Item.Id}/versions/{Version(withV2, 2).Id}", author,
            new SaveTextNoteDraftRequest(Version(withV2, 2).Version, [new(DefaultLanguage, "V2 title", "V2 body")])));
        var second = await ActAsync(reviewer, await ActAsync(author, saved, null, "submit", number: 2), null, "approve-and-publish", number: 2);

        // A write response (create version): v3 Draft and v2 Published carry text, the Superseded v1 does not.
        var withV3 = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{second.Item.Id}/versions", author,
            new CreateContentVersionRequest(Version(second, 2).Id, second.Item.Version)), HttpStatusCode.Created);
        Assert.NotNull(Version(withV3, 3).Translations);
        Assert.NotNull(Version(withV3, 2).Translations);
        Assert.Null(Version(withV3, 1).Translations);

        var detail = await GetAsync(author, first.Item.Id);
        Assert.Equal(["Draft", "Published", "Superseded"], detail.Versions.Select(version => version.State));
        Assert.Equal(("V2 title", "V2 body"), Version(detail, 3).Translations!.Select(text => (text.Title, text.Body)).Single());
        Assert.Equal(("V2 title", "V2 body"), Version(detail, 2).Translations!.Select(text => (text.Title, text.Body)).Single());
        Assert.Null(Version(detail, 1).Translations);
        string[] both = [.. new[] { DefaultLanguage, OtherLanguage }.Order(StringComparer.Ordinal)];
        Assert.Equal(both, Version(detail, 1).Languages);
        Assert.Equal([DefaultLanguage], Version(detail, 2).Languages);
        Assert.Equal("Approved", Assert.Single(Version(detail, 1).Decisions).Kind);
        Assert.Equal("V2 title", detail.Item.Title);

        // The Superseded version's full text, on demand; never cached.
        using var response = await _api.SendAsync(HttpMethod.Get, $"{Items}/{first.Item.Id}/versions/{Version(detail, 1).Id}", reviewer);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var v1 = await ReadAsync<ContentVersionResponse>(response);
        Assert.Equal(("Superseded", 1), (v1.State, v1.Number));
        Assert.Equal(both, v1.Languages);
        Assert.Equal(
            new[] { (DefaultLanguage, "V1 title", "V1 body"), (OtherLanguage, "V1 other", "V1 other body") }.OrderBy(text => text.Item1, StringComparer.Ordinal),
            v1.Translations!.Select(text => (text.LanguageCode, text.Title, text.Body)));
        Assert.Equal(Version(detail, 1).Version, v1.Version);
    }

    /// <summary>
    /// The version endpoint applies the item's read rules: a content permission (403), the class scope (404 item), the
    /// version belonging to that item and being visible to the caller (404 version, the same as a missing one).
    /// </summary>
    [Fact]
    public async Task VersionEndpoint_KeepsTheReadRules_AndNeverServesAVersionOfAnotherItem()
    {
        var (author, colleague) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author, "Class", Class6);
        var other = await CreateAsync(author, "Class", Class6);
        var outsider = await AdminAsync(Class9);
        var path = $"{Items}/{draft.Item.Id}/versions/{Version(draft, 1).Id}";

        Assert.Equal(Version(draft, 1).Id, (await ReadAsync<ContentVersionResponse>(await _api.SendAsync(HttpMethod.Get, path, author))).Id);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{draft.Item.Id}/versions/{Version(other, 1).Id}", author),
            HttpStatusCode.NotFound, ContentErrorCodes.VersionNotFound);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{draft.Item.Id}/versions/{Guid.NewGuid()}", author),
            HttpStatusCode.NotFound, ContentErrorCodes.VersionNotFound);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{Guid.NewGuid()}/versions/{Version(draft, 1).Id}", author),
            HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        // Another author's Draft is invisible to a colleague with every content permission.
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, path, colleague), HttpStatusCode.NotFound, ContentErrorCodes.VersionNotFound);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, path, outsider), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);

        ResetPermissions();
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, path, author), HttpStatusCode.Forbidden, "auth.forbidden");
    }

    /// <summary>The item and version reads use the same number of content queries for 2 versions as for 6 (no N+1).</summary>
    [Fact]
    public async Task ItemAndVersionReads_UseAFixedNumberOfQueries_WhateverTheNumberOfVersions()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var small = await PublishedVersionsAsync(author, reviewer, 2);
        var large = await PublishedVersionsAsync(author, reviewer, 6);

        async Task<int> CountAsync(string path)
        {
            factory.ContentQueries.Reset();
            using var response = await _api.SendAsync(HttpMethod.Get, path, author);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return factory.ContentQueries.Count;
        }

        var smallItem = await CountAsync($"{Items}/{small.Item.Id}");
        Assert.Equal(smallItem, await CountAsync($"{Items}/{large.Item.Id}"));
        Assert.InRange(smallItem, 1, 8);
        var smallVersion = await CountAsync($"{Items}/{small.Item.Id}/versions/{Version(small, 1).Id}");
        Assert.Equal(smallVersion, await CountAsync($"{Items}/{large.Item.Id}/versions/{Version(large, 1).Id}"));
        Assert.Equal(6, (await GetAsync(author, large.Item.Id)).Versions.Count);
    }

    /// <summary>An item whose versions 1…<paramref name="count"/> were each published in turn (all but the last Superseded).</summary>
    private async Task<ContentItemDetailResponse> PublishedVersionsAsync(TestSessions.SignedIn author, TestSessions.SignedIn reviewer, int count)
    {
        var item = await ActAsync(reviewer, await ActAsync(author, await CreateAsync(author, "Class", Class6), null, "submit"), null, "approve-and-publish");
        for (var number = 2; number <= count; number++)
        {
            var withNext = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions", author,
                new CreateContentVersionRequest(Version(item, number - 1).Id, item.Item.Version)), HttpStatusCode.Created);
            item = await ActAsync(reviewer, await ActAsync(author, withNext, null, "submit", number), null, "approve-and-publish", number);
        }

        return item;
    }

    // ---------------------------------------------------------------- the item lock carries languages, not texts (C0 follow-up)

    /// <summary>
    /// The lock returns each version's languages only (a write never needs every version's text); the one text a write
    /// needs, a new version's source, is read on its own inside the transaction. Creating a version still copies the
    /// source's texts in every language, and submit still checks the default language.
    /// </summary>
    [Fact]
    public async Task ItemLock_CarriesLanguagesOnly_AndANewVersionStillCopiesItsSourcesTexts()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var created = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, Items, author,
            new CreateTextNoteRequest("Class", Class6, [new(OtherLanguage, "Other title", "Other body"), new(DefaultLanguage, "Default title", "Default body")])),
            HttpStatusCode.Created);
        var v1 = Version(created, 1);
        string[] languages = [.. new[] { DefaultLanguage, OtherLanguage }.Order(StringComparer.Ordinal)];

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<IContentItemRepository>();
            await Assert.ThrowsAsync<InvalidOperationException>(() => repository.GetTranslationsAsync(v1.Id, CancellationToken.None));
            await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async token =>
            {
                var locked = await repository.LockItemAsync(created.Item.Id, token);
                Assert.Equal(languages, Assert.Single(locked!.Versions).LanguageCodes);
                var texts = await repository.GetTranslationsAsync(v1.Id, token);
                Assert.Equal(languages, texts.Select(text => text.LanguageCode));
                Assert.Equal(("Default title", "Default body"), texts.Where(text => text.LanguageCode == DefaultLanguage).Select(text => (text.Title, text.Body)).Single());
            });
        }

        var published = await ActAsync(reviewer, await ActAsync(author, created, v1, "submit"), null, "approve-and-publish");
        var withV2 = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{published.Item.Id}/versions", author,
            new CreateContentVersionRequest(v1.Id, published.Item.Version)), HttpStatusCode.Created);

        Assert.Equal(
            Version(withV2, 1).Translations!.Select(text => (text.LanguageCode, text.Title, text.Body)),
            Version(withV2, 2).Translations!.Select(text => (text.LanguageCode, text.Title, text.Body)));
        Assert.Equal(2, Version(withV2, 2).Translations!.Count);
        Assert.Equal(
            string.Join(",", languages),
            _api.Db.Single($"SELECT string_agg(l, ',' ORDER BY l COLLATE \"C\") FROM audit.audit_logs, jsonb_array_elements_text(changes -> 'languages') l " +
                           $"WHERE action = 'content.version_created' AND entity_id = '{Version(withV2, 2).Id}'"));
    }

    // ---------------------------------------------------------------- repository transaction guard (C0 follow-up)

    /// <summary>The repository writes whose only transaction check ran inside <c>Update</c>, after their statement started.</summary>
    public static TheoryData<string> GuardedWrites => new() { "Submit", "Retract", "RequestRevision", "ArchiveVersion", "ArchiveItem" };

    /// <summary>
    /// A content write must refuse to run outside <see cref="ITransactionRunner"/> before any SQL starts. Called without
    /// a transaction, it throws and leaves the database exactly as it was: the target row and every content row. A
    /// statement that started anyway would autocommit on its own, so the target row is watched for a while afterwards.
    /// </summary>
    [Theory]
    [MemberData(nameof(GuardedWrites))]
    public async Task Repository_GuardedWriteWithoutTransaction_ThrowsBeforeAnySql_AndChangesNothing(string write)
    {
        var target = await GuardTargetAsync(write);
        var row = TargetRow(target);
        var content = ContentSnapshot();

        await using var scope = factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IContentItemRepository>();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => RunGuardedWrite(repository, target, CancellationToken.None));
        Assert.Contains("must run inside ITransactionRunner", error.Message, StringComparison.Ordinal);

        Assert.Equal(row, await TargetRowAfterSettlingAsync(target, row));
        Assert.Equal(content, ContentSnapshot());
    }

    /// <summary>The positive control: the same write inside <see cref="ITransactionRunner"/> applies its change.</summary>
    [Theory]
    [MemberData(nameof(GuardedWrites))]
    public async Task Repository_GuardedWriteInsideTransaction_AppliesTheChange(string write)
    {
        var target = await GuardTargetAsync(write);
        var row = TargetRow(target);

        await using var scope = factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IContentItemRepository>();
        await scope.ServiceProvider.GetRequiredService<ITransactionRunner>()
            .ExecuteAsync(token => RunGuardedWrite(repository, target, token));

        Assert.NotEqual(row, TargetRow(target));
        Assert.Equal(target.ExpectedState, TargetState(target));
    }

    /// <summary>The item or version a guarded write targets, prepared through the real API in the state the write needs.</summary>
    private sealed record GuardTarget(string Write, Guid ItemId, Guid VersionId, Guid AuthorId, Guid DecisionId, string RequiredLanguage, string ExpectedState);

    private async Task<GuardTarget> GuardTargetAsync(string write)
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var item = await CreateAsync(author, "Class", Class6);
        if (write is "Retract" or "RequestRevision")
        {
            item = await ActAsync(author, item, null, "submit");
        }
        else if (write == "ArchiveItem")
        {
            item = await ActAsync(author, item, null, "archive"); // no open version, nothing published: archivable
        }

        var decision = Guid.Empty;
        if (write == "RequestRevision")
        {
            // The RevisionRequested decision the new state refers to (the handler writes it in the same transaction).
            decision = Guid.NewGuid();
            await using var scope = factory.Services.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IContentItemRepository>();
            var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
            await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(token => repository.InsertDecisionAsync(
                new NewContentDecision(decision, Version(item, 1).Id, author.UserId, reviewer.UserId, ContentDecisionKind.RevisionRequested, "Add an example.", now),
                token));
        }

        var expected = write switch
        {
            "Submit" => "Submitted",
            "Retract" => "Retracted",
            "RequestRevision" => "RevisionRequested",
            "ArchiveVersion" or "ArchiveItem" => "Archived",
            _ => throw new ArgumentOutOfRangeException(nameof(write), write, null),
        };
        return new GuardTarget(write, item.Item.Id, Version(item, 1).Id, author.UserId, decision, DefaultLanguage, expected);
    }

    private Task RunGuardedWrite(IContentItemRepository repository, GuardTarget target, CancellationToken token)
    {
        var at = factory.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        return target.Write switch
        {
            "Submit" => repository.SubmitAsync(target.VersionId, target.RequiredLanguage, at, token),
            "Retract" => repository.RetractAsync(target.VersionId, at, token),
            "RequestRevision" => repository.RequestRevisionAsync(target.VersionId, target.DecisionId, token),
            "ArchiveVersion" => repository.ArchiveVersionAsync(target.VersionId, target.AuthorId, at, token),
            "ArchiveItem" => repository.ArchiveItemAsync(target.ItemId, target.AuthorId, at, token),
            _ => throw new ArgumentOutOfRangeException(nameof(target), target.Write, null),
        };
    }

    /// <summary>The whole target row (item for an item write, version otherwise), as one hash.</summary>
    private string TargetRow(GuardTarget target) => target.Write == "ArchiveItem"
        ? _api.Db.Single($"SELECT md5(i::text) FROM content.items i WHERE id = '{target.ItemId}'")
        : _api.Db.Single($"SELECT md5(v::text) FROM content.versions v WHERE id = '{target.VersionId}'");

    private string TargetState(GuardTarget target) => target.Write == "ArchiveItem"
        ? _api.Db.Single($"SELECT status FROM content.items WHERE id = '{target.ItemId}'")
        : _api.Db.Single($"SELECT state FROM content.versions WHERE id = '{target.VersionId}'");

    /// <summary>
    /// The target row once a statement the call may have started has had time to autocommit: returned at the first
    /// change, or after two seconds without one.
    /// </summary>
    private async Task<string> TargetRowAfterSettlingAsync(GuardTarget target, string before)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            var now = TargetRow(target);
            if (now != before || watch.Elapsed > TimeSpan.FromSeconds(2))
            {
                return now;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100));
        }
    }

    // ---------------------------------------------------------------- C.2: the entitlement check before milestone D

    /// <summary>Until the Subscription module exists, the registered entitlement check grants nothing to anyone (fail closed).</summary>
    [Fact]
    public async Task SubscriptionEntitlements_GrantNothing_UntilTheSubscriptionModuleExists()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var entitlements = scope.ServiceProvider.GetRequiredService<LearningPlatform.Application.Subscription.ISubscriptionEntitlements>();
        Assert.Equal("NoSubscriptionEntitlements", entitlements.GetType().Name);
        foreach (var classId in AcademicReferenceData.Classes.Select(schoolClass => schoolClass.Id))
        {
            Assert.False(await entitlements.HasActiveEntitlementAsync(Guid.NewGuid(), classId));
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

    /// <summary>No AcademicAdmin permissions. Academic rows are never reset here: content references them and is never deleted.</summary>
    private void ResetPermissions() =>
        _api.Db.Execute($"DELETE FROM identity.role_permissions WHERE role_id = '{SystemRoles.AcademicAdminId}'");

    private void GrantAcademicAdmin(params string[] codes)
    {
        foreach (var code in codes)
        {
            _api.Db.Execute(
                "INSERT INTO identity.role_permissions (role_id, permission_id) " +
                $"VALUES ('{SystemRoles.AcademicAdminId}', '{PermissionId(code)}') ON CONFLICT DO NOTHING");
        }
    }

    private static Guid PermissionId(string code) => Permissions.Catalog.Single(entry => entry.Code == code).Id;

    private CreateTextNoteRequest NewNote(string kind, Guid anchor) => new(kind, anchor, [new(DefaultLanguage, "Title", "# Heading\n\nBody")]);

    private async Task<ContentItemDetailResponse> CreateAsync(TestSessions.SignedIn caller, string kind, Guid anchor) =>
        await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, Items, caller, NewNote(kind, anchor)), HttpStatusCode.Created);

    private async Task<ContentItemDetailResponse> GetAsync(TestSessions.SignedIn caller, Guid itemId) =>
        await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"{Items}/{itemId}", caller));

    private async Task<PagedResponse<ContentItemSummaryResponse>> ListAsync(TestSessions.SignedIn caller, string kind, Guid anchor) =>
        await ReadAsync<PagedResponse<ContentItemSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, $"{Items}?anchorKind={kind}&anchorId={anchor}", caller));

    /// <summary>A version action with the version's token; <paramref name="version"/> null means the version numbered <paramref name="number"/>.</summary>
    private async Task<ContentItemDetailResponse> ActAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, ContentVersionResponse? version, string operation, int number = 1) =>
        await ReadAsync<ContentItemDetailResponse>(await ActRawAsync(caller, item, version ?? Version(item, number), operation));

    private Task<HttpResponseMessage> ActRawAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, ContentVersionResponse version, string operation) =>
        _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions/{version.Id}/{operation}", caller, new ContentVersionActionRequest(version.Version));

    private static ContentVersionResponse Version(ContentItemDetailResponse item, int number) => item.Versions.Single(version => version.Number == number);

    private async Task<ContentItemDetailResponse> PublishedTwiceThenWithdrawnAsync(TestSessions.SignedIn author, TestSessions.SignedIn reviewer)
    {
        var first = await ActAsync(reviewer, await ActAsync(author, await CreateAsync(author, "Class", Class6), null, "submit"), null, "approve-and-publish");
        var withV2 = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{first.Item.Id}/versions", author,
            new CreateContentVersionRequest(Version(first, 1).Id, first.Item.Version)), HttpStatusCode.Created);
        var second = await ActAsync(reviewer, await ActAsync(author, withV2, Version(withV2, 2), "submit"), null, "approve-and-publish", number: 2);
        return await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{second.Item.Id}/versions/{Version(second, 2).Id}/withdraw", reviewer,
            new WithdrawContentRequest(Version(second, 2).Version, "Other", "Outdated.")));
    }

    private Guid PublishedSubject(Guid classId)
    {
        var subject = _api.InsertSubject(classId, $"C0L{Random.Shared.Next(10000, 99999)}");
        Publish("subjects", subject);
        return subject;
    }

    private void Publish(string table, Guid id) =>
        _api.Db.Execute($"UPDATE academic.{table} SET status = 'Published', published_at = now(), first_published_at = now() WHERE id = '{id}'");

    private async Task<PublishedTextNote?> VisiblePublishedAsync(Guid itemId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IContentReadQueries>().GetVisiblePublishedAsync(itemId);
    }

    /// <summary>The route template of every content endpoint (attribute routing on <c>ContentItemsController</c>).</summary>
    private const string ContentRoute = "api/v{version:apiVersion}/content/items";

    /// <summary>"METHOD template" of every endpoint the running API maps under <see cref="ContentRoute"/>, sorted.</summary>
    private IEnumerable<string> MappedContentEndpoints() =>
        factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(endpoint => (endpoint, template: endpoint.RoutePattern.RawText!.TrimStart('/')))
            .Where(entry => entry.template.StartsWith(ContentRoute, StringComparison.Ordinal))
            .SelectMany(entry => (entry.endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Select(method => $"{method} {entry.template}"))
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>Every content row that a refused request must leave alone: items, versions, decision counts, translation text and files.</summary>
    private string ContentSnapshot() =>
        _api.Db.Single(
            "SELECT count(*)::text || '#' || coalesce(string_agg(i.id::text || ':' || i.status || ':' || coalesce(i.published_version_id::text, '-'), ',' ORDER BY i.id), '') " +
            "FROM content.items i") + "|" +
        _api.Db.Single(
            "SELECT count(*)::text || '#' || coalesce(string_agg(v.id::text || ':' || v.state || ':' || " +
            "(SELECT count(*) FROM content.version_decisions d WHERE d.version_id = v.id)::text || ':' || " +
            "coalesce((SELECT string_agg(t.language_code || '=' || md5(t.title || '|' || t.body), ',' ORDER BY t.language_code) " +
            "FROM content.text_note_translations t WHERE t.version_id = v.id), ''), ';' ORDER BY v.id), '') FROM content.versions v") + "|" +
        _api.Db.Single(
            "SELECT count(*)::text || '#' || coalesce(string_agg(a.id::text || ':' || a.storage_key || ':' || encode(a.sha256, 'hex'), ',' ORDER BY a.id), '') " +
            "FROM content.version_assets a");

    /// <summary>All audit events (any action), so a refused request that wrote any event would show.</summary>
    private string AuditCount() => _api.Db.Single("SELECT count(*)::text FROM audit.audit_logs");

    /// <summary>A new Active curriculum edition for this test only (the seeded edition is never changed).</summary>
    private Guid InsertTestEdition()
    {
        var id = Guid.NewGuid();
        var code = $"TEST-{id:N}".ToUpperInvariant();
        _api.Db.Execute("INSERT INTO academic.curriculum_editions (id, code, label, board, stream, primary_language_code, status, is_provisional, created_at) " +
            $"VALUES ('{id}', '{code}', 'C0 test edition', 'NCTB', 'BanglaVersion', 'bn', 'Active', true, now())");
        return id;
    }

    private Guid InsertSubjectIn(Guid edition, Guid classId, string code)
    {
        var id = Guid.NewGuid();
        _api.Db.Execute($"INSERT INTO academic.subjects (id, edition_id, class_id, code, display_order, created_at) VALUES ('{id}', '{edition}', '{classId}', '{code}', 1, now()); " +
            $"INSERT INTO academic.subject_translations (subject_id, language_code, name, created_at) VALUES ('{id}', 'bn', 'বিষয় {code}', now());");
        return id;
    }

    private string AuditActions(string action) => _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = '{action}'");

    /// <summary>A never-published Draft L1 node of <paramref name="kind"/> in Class 6, with its Draft ancestors (deletable).</summary>
    private Guid NewDraftAnchor(string kind)
    {
        var subject = _api.InsertSubject(Class6, $"C0R{Random.Shared.Next(10000, 99999)}");
        if (kind == "Subject")
        {
            return subject;
        }

        var chapter = _api.InsertChild("chapters", "subject_id", subject);
        if (kind == "Chapter")
        {
            return chapter;
        }

        var topic = _api.InsertChild("topics", "chapter_id", chapter);
        return kind == "Topic" ? topic : _api.InsertChild("subtopics", "topic_id", topic);
    }

    private string AuditFloor() => _api.Db.Single("SELECT coalesce(max(occurred_at), '-infinity')::text FROM audit.audit_logs");

    private string AuditSince(string floor) => _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action LIKE 'content.%' AND occurred_at > '{floor}'");

    private static string Title(string json)
    {
        using var document = System.Text.Json.JsonDocument.Parse(json);
        return document.RootElement.GetProperty("title").GetString()!;
    }

    private static string WithoutTrace(string json)
    {
        using var document = System.Text.Json.JsonDocument.Parse(json);
        return string.Join('|', document.RootElement.EnumerateObject()
            .Where(property => property.Name is not ("traceId" or "correlationId" or "instance"))
            .Select(property => $"{property.Name}={property.Value}"));
    }
}

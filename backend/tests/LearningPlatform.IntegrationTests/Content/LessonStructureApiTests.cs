using System.Net;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Subscription;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Content;

/// <summary>
/// Own container (these tests change the AcademicAdmin role's permissions) with a private temporary storage directory and
/// the test entitlement double (nothing is granted unless a test grants it, like the real check until milestone D).
/// </summary>
public sealed class LessonStructureApiFactory : ContainersApiFactory
{
    public string StorageRoot { get; } = Path.Combine(Path.GetTempPath(), "lp-tests-storage-" + Guid.NewGuid().ToString("N"));

    public TestEntitlements Entitlements { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("FileStorage:Provider", "Local");
        builder.UseSetting("FileStorage:Local:RootPath", StorageRoot);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISubscriptionEntitlements>();
            services.AddSingleton<ISubscriptionEntitlements>(Entitlements);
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
/// L2.1 (owner decisions A and B, 2026-12-17) through the real API against a DISPOSABLE database: the lesson kind of a
/// TextNote version (default Note, chosen on create, changed only in a Draft, inherited by a new version, reviewed and
/// published with it, filtered on in admin lists) and its database rules; the authors' order of an anchor's lessons
/// (read, audited reorder with an order token, every refusal, lessons others cannot see kept in place, concurrent
/// reorders); Students reading lessons in that order with their kinds; and Student files: listed and served only with an
/// active entitlement, only of the published version, never for a preview (OB-7).
/// </summary>
public sealed class LessonStructureApiTests(LessonStructureApiFactory factory) : IClassFixture<LessonStructureApiFactory>
{
    private const string Items = "/api/v1/content/items";
    private const string Mine = "/api/v1/me/content";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    private string DefaultLanguage => _api.Db.Single("SELECT value #>> '{}' FROM platform.settings WHERE key = 'localization.default_language'");

    // ---------------------------------------------------------------- lesson kind

    [Fact]
    public async Task Kind_DefaultsToNote_IsChosenOnCreate_ChangesOnlyInADraft_IsInherited_AndIsPublishedWithTheVersion()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var plain = await CreateAsync(author, "Class", Class6, "Plain");
        Assert.Equal(("Note", "Note"), (plain.Item.Kind, Version(plain, 1).Kind));
        Assert.Equal("Note", Audit(plain.Item.Id, "content.item_created", "changes->>'kind'"));

        var example = await CreateAsync(author, "Class", Class6, "Worked example", kind: "Example");
        Assert.Equal(("Example", "Example"), (example.Item.Kind, Version(example, 1).Kind));

        // The author changes the Draft's kind; saving without a kind keeps it.
        var formula = await SaveAsync(author, example, Version(example, 1), "Worked example", "Formula");
        Assert.Equal("Formula", Version(formula, 1).Kind);
        Assert.Equal("Formula|Example", _api.Db.Single(
            $"SELECT (changes->>'kind') || '|' || (changes->>'previousKind') FROM audit.audit_logs WHERE entity_id = '{Version(example, 1).Id}' AND action = 'content.draft_updated' AND changes->>'kind' IS NOT NULL"));
        var kept = await SaveAsync(author, formula, Version(formula, 1), "Worked example, edited", null);
        Assert.Equal("Formula", Version(kept, 1).Kind);

        // Submitted: no change any more (and the database refuses it too, see the database test).
        var submitted = await ActAsync(author, kept, null, "submit");
        await AssertProblemAsync(await SaveRawAsync(author, submitted, Version(submitted, 1), "Worked example", "Definition"),
            HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VersionNotEditable);
        var published = await ActAsync(reviewer, submitted, null, "approve-and-publish");
        Assert.Equal("Formula", published.Item.Kind);

        // A new version starts with its source's kind; changing it there leaves the published version as it is.
        var withDraft = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{published.Item.Id}/versions", author,
            new CreateContentVersionRequest(Version(published, 1).Id, published.Item.Version)), HttpStatusCode.Created);
        Assert.Equal("Formula", Version(withDraft, 2).Kind);
        var changed = await SaveAsync(author, withDraft, Version(withDraft, 2), "Worked example", "Definition");
        Assert.Equal(("Definition", "Formula", "Formula"), (Version(changed, 2).Kind, Version(changed, 1).Kind, changed.Item.Kind));

        // Published with the version: Students then see the new kind.
        var student = await StudentAsync(Class6);
        factory.Entitlements.Grant(student.UserId, Class6);
        Assert.Equal("Formula", (await StudentReadAsync(student, published.Item.Id)).Kind);
        var republished = await ActAsync(reviewer, await ActAsync(author, changed, Version(changed, 2), "submit"), Version(changed, 2), "approve-and-publish");
        Assert.Equal("Definition", republished.Item.Kind);
        Assert.Equal("Definition", (await StudentReadAsync(student, published.Item.Id)).Kind);
    }

    [Fact]
    public async Task Kind_MustBeAnExactNameFromTheList()
    {
        var (author, _) = await TwoAdminsAsync(Class6);
        var draft = await CreateAsync(author, "Class", Class6, "Draft");
        foreach (var kind in new[] { "Quiz", "example", " Example", "0", "" })
        {
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, Items, author,
                new CreateTextNoteRequest("Class", Class6, [new(DefaultLanguage, "T", "B")], kind)), HttpStatusCode.BadRequest, "validation.failed");
            await AssertProblemAsync(await SaveRawAsync(author, draft, Version(draft, 1), "T", kind), HttpStatusCode.BadRequest, "validation.failed");
        }

        Assert.Equal("Note", Version(await GetAsync(author, draft.Item.Id), 1).Kind);
    }

    [Fact]
    public async Task KindFilter_ListsLessonsByTheirShownVersionsKind_WithTheReadRules()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var subject = PublishedSubject(Class6);
        // Shown version: the published one (Example), although its new Draft is a Formula.
        var published = await PublishedAsync(author, reviewer, "Subject", subject, "Published example", kind: "Example");
        var withDraft = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{published.Item.Id}/versions", author,
            new CreateContentVersionRequest(Version(published, 1).Id, published.Item.Version)), HttpStatusCode.Created);
        await SaveAsync(author, withDraft, Version(withDraft, 2), "Published example", "Formula");
        var formula = await CreateAsync(author, "Subject", subject, "Draft formula", kind: "Formula");
        // Someone else's Draft is not visible to the author.
        var other = await AdminAsync(Class6);
        await CreateAsync(other, "Subject", subject, "Other's formula", kind: "Formula");

        Assert.Equal([published.Item.Id], (await FilterAsync(author, subject, "Example")).Items.Select(item => item.Id));
        var formulas = await FilterAsync(author, subject, "Formula");
        Assert.Equal([formula.Item.Id], formulas.Items.Select(item => item.Id));
        Assert.Equal(1, formulas.TotalCount);
        Assert.All(formulas.Items, item => Assert.Equal("Formula", item.Kind));
        Assert.Empty((await FilterAsync(author, subject, "StepByStep")).Items);
        // The reviewer sees neither unsubmitted Draft.
        Assert.Empty((await FilterAsync(reviewer, subject, "Formula")).Items);

        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}?anchorKind=Subject&anchorId={subject}&kind=Quiz", reviewer),
            HttpStatusCode.BadRequest, "validation.failed");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}?anchorKind=Subject&anchorId={subject}&kind=Example&contentType=McqQuestion", reviewer),
            HttpStatusCode.BadRequest, "validation.failed");
        Assert.Single((await ReadAsync<PagedResponse<ContentItemSummaryResponse>>(await _api.SendAsync(HttpMethod.Get,
            $"{Items}?anchorKind=Subject&anchorId={subject}&kind=Example&contentType=TextNote", reviewer))).Items);
    }

    [Fact]
    public async Task Kind_DatabaseRules_HoldForDirectWrites()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var published = await PublishedAsync(author, reviewer, "Class", Class6, "Published", kind: "Example");
        var draft = await CreateAsync(author, "Class", Class6, "Draft", kind: "Overview");
        var publishedVersion = Version(published, 1).Id;
        var draftVersion = Version(draft, 1).Id;

        // Only a Draft's kind changes; a kind is never removed; only kinds from the list.
        Assert.Equal(PostgresErrorCodes.CheckViolation, Refused($"UPDATE content.versions SET kind = 'Note' WHERE id = '{publishedVersion}'"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, Refused($"UPDATE content.versions SET kind = NULL WHERE id = '{draftVersion}'"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, Refused($"UPDATE content.versions SET kind = 'Quiz' WHERE id = '{draftVersion}'"));
        _api.Db.Execute($"UPDATE content.versions SET kind = 'Explanation' WHERE id = '{draftVersion}'");

        // A new lesson version takes its source's kind (given or defaulted), never another one.
        var v2 = Guid.NewGuid();
        Assert.Equal(PostgresErrorCodes.CheckViolation, Refused(InsertVersion(v2, published.Item.Id, 2, author.UserId, publishedVersion, "'Formula'")));
        _api.Db.Execute(InsertVersion(v2, published.Item.Id, 2, author.UserId, publishedVersion, "NULL"));
        Assert.Equal("Example", _api.Db.Single($"SELECT kind FROM content.versions WHERE id = '{v2}'"));

        // A question version never has a kind; a lesson version without a source defaults to Note.
        var question = Guid.NewGuid();
        _api.Db.Execute(
            "INSERT INTO content.items (id, class_id, anchor_kind, content_type, status, created_by, created_at) " +
            $"VALUES ('{question}', '{Class6}', 'Class', 'McqQuestion', 'Active', '{author.UserId}', now())");
        Assert.Equal(PostgresErrorCodes.CheckViolation, Refused(InsertVersion(Guid.NewGuid(), question, 1, author.UserId, null, "'Note'")));
        var questionVersion = Guid.NewGuid();
        _api.Db.Execute(InsertVersion(questionVersion, question, 1, author.UserId, null, "NULL"));
        Assert.Equal("<null>", _api.Db.Single($"SELECT coalesce(kind, '<null>') FROM content.versions WHERE id = '{questionVersion}'"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, Refused($"UPDATE content.versions SET kind = 'Note' WHERE id = '{questionVersion}'"));

        var lesson = Guid.NewGuid();
        _api.Db.Execute(
            "INSERT INTO content.items (id, class_id, anchor_kind, content_type, status, created_by, created_at) " +
            $"VALUES ('{lesson}', '{Class6}', 'Class', 'TextNote', 'Active', '{author.UserId}', now())");
        var lessonVersion = Guid.NewGuid();
        _api.Db.Execute(InsertVersion(lessonVersion, lesson, 1, author.UserId, null, "NULL"));
        Assert.Equal("Note", _api.Db.Single($"SELECT kind FROM content.versions WHERE id = '{lessonVersion}'"));
    }

    // ---------------------------------------------------------------- order

    [Fact]
    public async Task Order_StartsInCreationOrder_AReorderMovesTheLessonsOnceAudited_AndStudentsFollowIt()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var subject = PublishedSubject(Class6);
        var first = await PublishedAsync(author, reviewer, "Subject", subject, "First", kind: "Overview");
        var second = await PublishedAsync(author, reviewer, "Subject", subject, "Second", kind: "Definition");
        var third = await PublishedAsync(author, reviewer, "Subject", subject, "Third", kind: "Example");
        // An archived lesson is never ordered (nor shown).
        var gone = await CreateAsync(author, "Subject", subject, "Gone");
        var goneArchived = await ActAsync(author, gone, null, "archive");
        await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{gone.Item.Id}/archive", author,
            new ArchiveContentItemRequest(goneArchived.Item.Version)));

        var order = await LessonsAsync(author, "Subject", subject);
        Assert.Equal([first.Item.Id, second.Item.Id, third.Item.Id], order.Items.Select(item => item.Id));
        Assert.Equal(["Overview", "Definition", "Example"], order.Items.Select(item => item.Kind));
        Assert.Equal(("Subject", subject), (order.AnchorKind, order.AnchorId));

        var reordered = await ReadAsync<ContentLessonOrderResponse>(await ReorderRawAsync(author, "Subject", subject,
            [third.Item.Id, first.Item.Id, second.Item.Id], order.Version));
        Assert.Equal([third.Item.Id, first.Item.Id, second.Item.Id], reordered.Items.Select(item => item.Id));
        Assert.NotEqual(order.Version, reordered.Version);
        Assert.Equal($"1|content_anchor|{Class6}|Subject", _api.Db.Single(
            $"SELECT count(*) || '|' || max(entity_type) || '|' || max(metadata->>'classId') || '|' || max(metadata->>'anchorKind') FROM audit.audit_logs WHERE action = 'content.items_reordered' AND entity_id = '{subject}'"));
        Assert.Equal($"[\"{third.Item.Id}\", \"{first.Item.Id}\", \"{second.Item.Id}\"]", _api.Db.Single(
            $"SELECT changes->'to' FROM audit.audit_logs WHERE action = 'content.items_reordered' AND entity_id = '{subject}'"));

        // The same order again: 200, nothing written or audited, the token unchanged.
        var again = await ReadAsync<ContentLessonOrderResponse>(await ReorderRawAsync(author, "Subject", subject,
            [third.Item.Id, first.Item.Id, second.Item.Id], reordered.Version));
        Assert.Equal(reordered.Version, again.Version);
        Assert.Equal("1", _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'content.items_reordered' AND entity_id = '{subject}'"));

        // Students read the published lessons in this order, with their kinds; a new lesson goes last.
        var fourth = await PublishedAsync(author, reviewer, "Subject", subject, "Fourth");
        var student = await StudentAsync(Class6);
        var list = await ReadAsync<PagedResponse<StudentContentItemResponse>>(await _api.SendAsync(HttpMethod.Get, $"{Mine}?anchorKind=Subject&anchorId={subject}", student));
        Assert.Equal([(third.Item.Id, "Example"), (first.Item.Id, "Overview"), (second.Item.Id, "Definition"), (fourth.Item.Id, "Note")],
            list.Items.Select(item => (item.Id, item.Kind)));
        // Paging follows the same order.
        var page2 = await ReadAsync<PagedResponse<StudentContentItemResponse>>(await _api.SendAsync(HttpMethod.Get,
            $"{Mine}?anchorKind=Subject&anchorId={subject}&page=2&pageSize=2", student));
        Assert.Equal([second.Item.Id, fourth.Item.Id], page2.Items.Select(item => item.Id));
    }

    [Fact]
    public async Task Order_RefusesStaleTokens_WrongLists_MissingPermissions_AndOtherScopes_WithoutChangingAnything()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var subject = PublishedSubject(Class6);
        var elsewhere = PublishedSubject(Class6);
        var a = await PublishedAsync(author, reviewer, "Subject", subject, "A");
        var b = await PublishedAsync(author, reviewer, "Subject", subject, "B");
        var foreign = await PublishedAsync(author, reviewer, "Subject", elsewhere, "Foreign");
        var order = await LessonsAsync(author, "Subject", subject);
        var moved = await ReadAsync<ContentLessonOrderResponse>(await ReorderRawAsync(author, "Subject", subject, [b.Item.Id, a.Item.Id], order.Version));
        var audit = ReorderAuditCount();

        // A stale token (the order changed since): 409, whatever the list.
        await AssertProblemAsync(await ReorderRawAsync(author, "Subject", subject, [a.Item.Id, b.Item.Id], order.Version), HttpStatusCode.Conflict, ContentErrorCodes.OrderConflict);
        // A new lesson changes the token too.
        var c = await CreateAsync(author, "Subject", subject, "C");
        await AssertProblemAsync(await ReorderRawAsync(author, "Subject", subject, [a.Item.Id, b.Item.Id], moved.Version), HttpStatusCode.Conflict, ContentErrorCodes.OrderConflict);
        var current = await LessonsAsync(author, "Subject", subject);
        Assert.Equal([b.Item.Id, a.Item.Id, c.Item.Id], current.Items.Select(item => item.Id));

        // Not exactly the lessons: 422 (missing one, a lesson of another anchor, an unknown id).
        await AssertProblemAsync(await ReorderRawAsync(author, "Subject", subject, [a.Item.Id, b.Item.Id], current.Version),
            HttpStatusCode.UnprocessableEntity, ContentErrorCodes.OrderItemsMismatch);
        await AssertProblemAsync(await ReorderRawAsync(author, "Subject", subject, [a.Item.Id, b.Item.Id, foreign.Item.Id], current.Version),
            HttpStatusCode.UnprocessableEntity, ContentErrorCodes.OrderItemsMismatch);
        await AssertProblemAsync(await ReorderRawAsync(author, "Subject", subject, [a.Item.Id, b.Item.Id, c.Item.Id, Guid.NewGuid()], current.Version),
            HttpStatusCode.UnprocessableEntity, ContentErrorCodes.OrderItemsMismatch);
        // Malformed: duplicates, empty, an empty id, a bad token, an unknown field.
        foreach (var json in new[]
        {
            $$"""{"itemIds":["{{a.Item.Id}}","{{a.Item.Id}}","{{b.Item.Id}}"],"version":"{{current.Version}}"}""",
            $$"""{"itemIds":[],"version":"{{current.Version}}"}""",
            $$"""{"itemIds":["{{Guid.Empty}}"],"version":"{{current.Version}}"}""",
            $$"""{"itemIds":["{{a.Item.Id}}"],"version":"12"}""",
            $$"""{"itemIds":["{{a.Item.Id}}"],"version":"{{current.Version}}","anchorId":"{{subject}}"}""",
        })
        {
            await AssertProblemAsync(await _api.SendRawAsync(HttpMethod.Put, LessonsPath("Subject", subject) + "/order", author, json),
                HttpStatusCode.BadRequest, "validation.failed");
        }

        // Outside the class scope, an unknown anchor or kind: 404 like a missing anchor.
        var outsider = await AdminAsync(Class9);
        var full = new[] { c.Item.Id, b.Item.Id, a.Item.Id };
        await AssertProblemAsync(await ReorderRawAsync(outsider, "Subject", subject, full, current.Version), HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, LessonsPath("Subject", subject), outsider), HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
        await AssertProblemAsync(await ReorderRawAsync(author, "Subject", Guid.NewGuid(), full, current.Version), HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
        await AssertProblemAsync(await ReorderRawAsync(author, "Lesson", subject, full, current.Version), HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
        await AssertProblemAsync(await ReorderRawAsync(author, "subject", subject, full, current.Version), HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);

        // Reordering needs content.author; reading any content permission; a Student neither.
        ResetPermissions();
        GrantAcademicAdmin(Permissions.ContentReview, Permissions.ContentWithdraw, Permissions.ContentPreview);
        await AssertProblemAsync(await ReorderRawAsync(reviewer, "Subject", subject, full, current.Version), HttpStatusCode.Forbidden, "auth.forbidden");
        // The reviewer cannot see the author's unsubmitted Draft, so their list (and token) has the two others only.
        Assert.Equal([b.Item.Id, a.Item.Id], (await LessonsAsync(reviewer, "Subject", subject)).Items.Select(item => item.Id));
        var student = await StudentAsync(Class6);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, LessonsPath("Subject", subject), student), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await ReorderRawAsync(student, "Subject", subject, full, current.Version), HttpStatusCode.Forbidden, "auth.forbidden");

        Assert.Equal(audit, ReorderAuditCount());
        Assert.Equal(current.Version, (await LessonsAsync(author, "Subject", subject)).Version);
    }

    [Fact]
    public async Task Order_MovesOnlyTheLessonsTheCallerSees_OthersKeepTheirPlaces()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var subject = PublishedSubject(Class6);
        var first = await PublishedAsync(author, reviewer, "Subject", subject, "First");
        var hidden = await CreateAsync(author, "Subject", subject, "Author's draft");
        var last = await PublishedAsync(author, reviewer, "Subject", subject, "Last");

        // Another author sees the two published lessons only (an unsubmitted Draft is its author's).
        var other = await AdminAsync(Class6);
        var theirs = await LessonsAsync(other, "Subject", subject);
        Assert.Equal([first.Item.Id, last.Item.Id], theirs.Items.Select(item => item.Id));
        Assert.DoesNotContain(hidden.Item.Id.ToString(), await (await _api.SendAsync(HttpMethod.Get, LessonsPath("Subject", subject), other)).Content.ReadAsStringAsync(),
            StringComparison.OrdinalIgnoreCase);
        // Naming the hidden lesson is refused like any unknown id.
        await AssertProblemAsync(await ReorderRawAsync(other, "Subject", subject, [last.Item.Id, hidden.Item.Id, first.Item.Id], theirs.Version),
            HttpStatusCode.UnprocessableEntity, ContentErrorCodes.OrderItemsMismatch);

        await ReadAsync<ContentLessonOrderResponse>(await ReorderRawAsync(other, "Subject", subject, [last.Item.Id, first.Item.Id], theirs.Version));

        // The hidden lesson kept its position between the two moved ones.
        Assert.Equal([last.Item.Id, hidden.Item.Id, first.Item.Id], (await LessonsAsync(author, "Subject", subject)).Items.Select(item => item.Id));
    }

    [Fact]
    public async Task Order_TwoConcurrentReordersFromTheSameList_OneWins_TheOtherIs409()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var subject = PublishedSubject(Class6);
        var ids = new List<Guid>();
        for (var index = 0; index < 4; index++)
        {
            ids.Add((await PublishedAsync(author, reviewer, "Subject", subject, $"Lesson {index}")).Item.Id);
        }

        var order = await LessonsAsync(author, "Subject", subject);
        Guid[] reversed = [.. Enumerable.Reverse(ids)];
        Guid[] rotated = [.. ids.Skip(1), ids[0]];
        var responses = await Task.WhenAll(
            ReorderRawAsync(author, "Subject", subject, reversed, order.Version),
            ReorderRawAsync(reviewer, "Subject", subject, rotated, order.Version));

        var statuses = responses.Select(response => response.StatusCode).Order().ToArray();
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], statuses);
        var winner = responses[0].StatusCode == HttpStatusCode.OK ? reversed : rotated;
        Assert.Equal(winner, (await LessonsAsync(author, "Subject", subject)).Items.Select(item => item.Id));
        Assert.Equal("1", _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = 'content.items_reordered' AND entity_id = '{subject}'"));
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    // ---------------------------------------------------------------- Student files

    [Fact]
    public async Task StudentFiles_NeedAnEntitlement_ArePublishedVersionFilesOnly_AndNeverOpenForAPreview()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6, Class9);
        var draft = await CreateAsync(author, "Class", Class6, "Lesson with files", kind: "FormulaSheet");
        var pdf = ContentAssetTestKit.Pdf(120_000);
        var png = ContentAssetTestKit.Png(4_000);
        var sheet = await UploadAsync(author, draft, Version(draft, 1), pdf, "Formula sheet.pdf");
        var figure = await UploadAsync(author, draft, Version(draft, 1), png, "figure.png");
        var published = await ActAsync(reviewer, await ActAsync(author, await GetAsync(author, draft.Item.Id), null, "submit"), null, "approve-and-publish");
        var preview = await SetPreviewAsync(reviewer, published, true);
        var locked = await PublishedAsync(author, reviewer, "Class", Class6, "Locked lesson");
        var lockedFile = await UploadToNewItemAsync(author, reviewer, Class6, "Locked with a file");
        var otherClass = await UploadToNewItemAsync(author, reviewer, Class9, "Class 9 lesson");
        var student = await StudentAsync(Class6);

        // Without an entitlement: a preview's text is readable, its files are neither listed nor served (OB-7).
        var asPreview = await StudentReadAsync(student, preview.Item.Id);
        Assert.Equal(("Preview", "FormulaSheet"), (asPreview.Access, asPreview.Kind));
        Assert.Empty(asPreview.Files);
        await AssertProblemAsync(await FileAsync(student, preview.Item.Id, sheet.Id), HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);
        await AssertProblemAsync(await FileAsync(student, lockedFile.Item, lockedFile.File), HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);
        await AssertProblemAsync(await FileAsync(student, locked.Item.Id, sheet.Id), HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);

        // With an entitlement for the class: the published version's files, metadata only, and their exact bytes.
        factory.Entitlements.Grant(student.UserId, Class6);
        using (var response = await _api.SendAsync(HttpMethod.Get, $"{Mine}/items/{preview.Item.Id}", student))
        {
            var body = await response.Content.ReadAsStringAsync();
            var read = await ReadAsync<StudentContentItemDetailResponse>(response);
            Assert.Equal("Subscribed", read.Access);
            Assert.Equal([(sheet.Id, "Pdf", "Formula sheet.pdf", 120_000L), (figure.Id, "Png", "figure.png", 4_000L)],
                read.Files.Select(file => (file.Id, file.Type, file.FileName, file.SizeBytes)));
            Assert.DoesNotContain(sheet.Sha256, body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(author.UserId.ToString(), body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Version(published, 1).Id.ToString(), body, StringComparison.OrdinalIgnoreCase);
        }

        using (var download = await FileAsync(student, preview.Item.Id, sheet.Id))
        {
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            Assert.Equal(pdf, await download.Content.ReadAsByteArrayAsync());
            Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
            Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal("no-store", download.Headers.CacheControl?.ToString());
            Assert.Equal("nosniff", download.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Contains("sandbox", download.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        }

        using (var download = await FileAsync(student, lockedFile.Item, lockedFile.File))
        {
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        }

        // Never another item's file, a random id, a lesson outside the approved classes, or a Draft's file.
        await AssertProblemAsync(await FileAsync(student, locked.Item.Id, sheet.Id), HttpStatusCode.NotFound, ContentErrorCodes.AssetNotFound);
        await AssertProblemAsync(await FileAsync(student, preview.Item.Id, Guid.NewGuid()), HttpStatusCode.NotFound, ContentErrorCodes.AssetNotFound);
        await AssertProblemAsync(await FileAsync(student, otherClass.Item, otherClass.File), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        await AssertProblemAsync(await FileAsync(student, Guid.NewGuid(), sheet.Id), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        var withDraft = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{preview.Item.Id}/versions", author,
            new CreateContentVersionRequest(Version(preview, 1).Id, (await GetAsync(author, preview.Item.Id)).Item.Version)), HttpStatusCode.Created);
        var copied = Version(withDraft, 2).Assets.Select(asset => asset.Id).ToArray();
        var added = await UploadAsync(author, withDraft, Version(withDraft, 2), ContentAssetTestKit.Pdf(9_000), "new.pdf");
        foreach (var draftFile in copied.Append(added.Id))
        {
            await AssertProblemAsync(await FileAsync(student, preview.Item.Id, draftFile), HttpStatusCode.NotFound, ContentErrorCodes.AssetNotFound);
        }

        // Once the new version is published, only its files are served; the superseded version's are gone for Students.
        await ActAsync(reviewer, await ActAsync(author, await GetAsync(author, preview.Item.Id), Version(withDraft, 2), "submit"), Version(withDraft, 2), "approve-and-publish");
        await AssertProblemAsync(await FileAsync(student, preview.Item.Id, sheet.Id), HttpStatusCode.NotFound, ContentErrorCodes.AssetNotFound);
        using (var download = await FileAsync(student, preview.Item.Id, added.Id))
        {
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        }

        Assert.Equal(3, (await StudentReadAsync(student, preview.Item.Id)).Files.Count);

        // Staff never use the Student route; a Student without approved access sees nothing.
        await AssertProblemAsync(await FileAsync(author, preview.Item.Id, added.Id), HttpStatusCode.Forbidden, "auth.forbidden");
        var stranger = await StudentAsync();
        factory.Entitlements.Grant(stranger.UserId, Class6);
        await AssertProblemAsync(await FileAsync(stranger, preview.Item.Id, added.Id), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
    }

    // ---------------------------------------------------------------- helpers

    private async Task<(TestSessions.SignedIn Author, TestSessions.SignedIn Reviewer)> TwoAdminsAsync(params Guid[] classes)
    {
        ResetPermissions();
        GrantAcademicAdmin(Permissions.ContentAuthor, Permissions.ContentReview, Permissions.ContentWithdraw, Permissions.ContentPreview);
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
        if (classes.Length > 0)
        {
            TestClassAccess.Approve(_api.Db, student.UserId, approver.UserId, classes);
        }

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

    private async Task<ContentItemDetailResponse> CreateAsync(TestSessions.SignedIn caller, string anchorKind, Guid anchor, string title, string? kind = null) =>
        await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, Items, caller,
            new CreateTextNoteRequest(anchorKind, anchor, [new(DefaultLanguage, title, "Body")], kind)), HttpStatusCode.Created);

    private async Task<ContentItemDetailResponse> PublishedAsync(
        TestSessions.SignedIn author, TestSessions.SignedIn reviewer, string anchorKind, Guid anchor, string title, string? kind = null) =>
        await ActAsync(reviewer, await ActAsync(author, await CreateAsync(author, anchorKind, anchor, title, kind), null, "submit"), null, "approve-and-publish");

    private async Task<ContentItemDetailResponse> ActAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, ContentVersionResponse? version, string operation)
    {
        var target = item.Versions.Single(candidate => candidate.Id == (version ?? Version(item, 1)).Id);
        return await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions/{target.Id}/{operation}", caller,
            new ContentVersionActionRequest(target.Version)));
    }

    private Task<HttpResponseMessage> SaveRawAsync(
        TestSessions.SignedIn caller, ContentItemDetailResponse item, ContentVersionResponse version, string title, string? kind) =>
        _api.SendAsync(HttpMethod.Put, $"{Items}/{item.Item.Id}/versions/{version.Id}", caller,
            new SaveTextNoteDraftRequest(version.Version, [new(DefaultLanguage, title, "Body")], kind));

    private async Task<ContentItemDetailResponse> SaveAsync(
        TestSessions.SignedIn caller, ContentItemDetailResponse item, ContentVersionResponse version, string title, string? kind) =>
        await ReadAsync<ContentItemDetailResponse>(await SaveRawAsync(caller, item, version, title, kind));

    private async Task<ContentItemDetailResponse> SetPreviewAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, bool preview) =>
        await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Put, $"{Items}/{item.Item.Id}/preview", caller,
            new SetContentPreviewRequest(preview, item.Item.Version)));

    private async Task<ContentItemDetailResponse> GetAsync(TestSessions.SignedIn caller, Guid itemId) =>
        await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"{Items}/{itemId}", caller));

    private async Task<PagedResponse<ContentItemSummaryResponse>> FilterAsync(TestSessions.SignedIn caller, Guid subject, string kind) =>
        await ReadAsync<PagedResponse<ContentItemSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, $"{Items}?anchorKind=Subject&anchorId={subject}&kind={kind}", caller));

    private static string LessonsPath(string anchorKind, Guid anchorId) => $"/api/v1/content/anchors/{anchorKind}/{anchorId}/lessons";

    private async Task<ContentLessonOrderResponse> LessonsAsync(TestSessions.SignedIn caller, string anchorKind, Guid anchorId)
    {
        using var response = await _api.SendAsync(HttpMethod.Get, LessonsPath(anchorKind, anchorId), caller);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return await ReadAsync<ContentLessonOrderResponse>(response);
    }

    private Task<HttpResponseMessage> ReorderRawAsync(TestSessions.SignedIn caller, string anchorKind, Guid anchorId, IReadOnlyList<Guid> ids, string version) =>
        _api.SendAsync(HttpMethod.Put, LessonsPath(anchorKind, anchorId) + "/order", caller, new ReorderContentLessonsRequest(ids, version));

    private string ReorderAuditCount() => _api.Db.Single("SELECT count(*) FROM audit.audit_logs WHERE action = 'content.items_reordered'");

    private async Task<StudentContentItemDetailResponse> StudentReadAsync(TestSessions.SignedIn student, Guid itemId) =>
        await ReadAsync<StudentContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"{Mine}/items/{itemId}", student));

    private Task<HttpResponseMessage> FileAsync(TestSessions.SignedIn caller, Guid itemId, Guid assetId) =>
        _api.SendAsync(HttpMethod.Get, $"{Mine}/items/{itemId}/files/{assetId}", caller);

    private async Task<ContentAssetResponse> UploadAsync(TestSessions.SignedIn author, ContentItemDetailResponse item, ContentVersionResponse version, byte[] bytes, string name) =>
        await ReadAsync<ContentAssetResponse>(await ContentAssetTestKit.UploadAsync(factory, $"{Items}/{item.Item.Id}/versions/{version.Id}/assets", author, bytes, name),
            HttpStatusCode.Created);

    /// <summary>A published lesson (not a preview) of <paramref name="classId"/> with one file.</summary>
    private async Task<(Guid Item, Guid File)> UploadToNewItemAsync(TestSessions.SignedIn author, TestSessions.SignedIn reviewer, Guid classId, string title)
    {
        var draft = await CreateAsync(author, "Class", classId, title);
        var file = await UploadAsync(author, draft, Version(draft, 1), ContentAssetTestKit.Pdf(1_000), "notes.pdf");
        await ActAsync(reviewer, await ActAsync(author, await GetAsync(author, draft.Item.Id), null, "submit"), null, "approve-and-publish");
        return (draft.Item.Id, file.Id);
    }

    private static ContentVersionResponse Version(ContentItemDetailResponse item, int number) => item.Versions.Single(version => version.Number == number);

    private string Audit(Guid entityId, string action, string expression) =>
        _api.Db.Single($"SELECT {expression} FROM audit.audit_logs WHERE entity_id = '{entityId}' AND action = '{action}'");

    private Guid PublishedSubject(Guid classId)
    {
        var subject = _api.InsertSubject(classId, $"L2S{Random.Shared.Next(10000, 99999)}");
        _api.Db.Execute($"UPDATE academic.subjects SET status = 'Published', published_at = now(), first_published_at = now() WHERE id = '{subject}'");
        return subject;
    }

    private static string InsertVersion(Guid id, Guid itemId, int number, Guid author, Guid? source, string kind) =>
        "INSERT INTO content.versions (id, item_id, number, state, author_id, source_version_id, created_at, kind) " +
        $"VALUES ('{id}', '{itemId}', {number}, 'Draft', '{author}', {(source is null ? "NULL" : $"'{source}'")}, now(), {kind})";

    /// <summary>The SQLSTATE of a refused statement (run as the superuser, outside the API).</summary>
    private string Refused(string sql)
    {
        var refused = Assert.Throws<PostgresException>(() => _api.Db.Execute(sql));
        return refused.SqlState;
    }
}

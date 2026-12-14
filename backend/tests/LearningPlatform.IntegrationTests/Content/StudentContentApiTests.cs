using System.Collections.Concurrent;
using System.Net;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Subscription;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Content;

/// <summary>
/// Own container: these tests change the AcademicAdmin role's permissions. The subscription entitlement check is a test
/// double that grants nothing unless a test grants it (the same fail-closed answer as the real one until milestone D).
/// </summary>
public sealed class StudentContentApiFactory : ContainersApiFactory
{
    public TestEntitlements Entitlements { get; } = new();

    public ContentQueryCounter ContentQueries { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISubscriptionEntitlements>();
            services.AddSingleton<ISubscriptionEntitlements>(Entitlements);
            services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(ContentQueries));
        });
    }
}

/// <summary>Entitlements granted by a test, per (Student, class); none by default.</summary>
public sealed class TestEntitlements : ISubscriptionEntitlements
{
    private readonly ConcurrentDictionary<(Guid StudentId, Guid ClassId), bool> _granted = new();

    public void Grant(Guid studentId, Guid classId) => _granted[(studentId, classId)] = true;

    public Task<bool> HasActiveEntitlementAsync(Guid studentId, Guid classId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_granted.ContainsKey((studentId, classId)));
}

/// <summary>
/// C.2 free previews and Student content (decisions of 2026-12-14) through the real API against a DISPOSABLE database:
/// the audited, permission-gated designation; the Student list (published items of a visible anchor in an approved
/// class, titles only, Preview or Locked); the Student read (a preview's published text; 403
/// content.subscription_required without any text for a locked item; 404 for everything not visible); Student role
/// only; approved class access as the first check and the entitlement as the second; bounded queries.
/// </summary>
public sealed class StudentContentApiTests(StudentContentApiFactory factory) : IClassFixture<StudentContentApiFactory>
{
    private const string Items = "/api/v1/content/items";
    private const string Mine = "/api/v1/me/content";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    private string DefaultLanguage => _api.Db.Single("SELECT value #>> '{}' FROM platform.settings WHERE key = 'localization.default_language'");

    private string OtherLanguage => DefaultLanguage == "bn" ? "en" : "bn";

    // ---------------------------------------------------------------- the designation (admin)

    [Fact]
    public async Task Preview_IsSetAndCleared_Audited_AndTheSameValueAgainChangesNothing()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var item = await PublishedAsync(author, reviewer, "Class", Class6, "Previewed");
        Assert.False(item.Item.IsPreview);

        var set = await SetPreviewAsync(reviewer, item, true);
        Assert.True(set.Item.IsPreview);
        Assert.NotEqual(item.Item.Version, set.Item.Version);
        Assert.Equal(["content.item_preview_set"], PreviewAudit(item.Item.Id));

        // The same value again: 200, nothing written, nothing audited (the token is unchanged).
        var again = await SetPreviewAsync(reviewer, set, true);
        Assert.Equal(set.Item.Version, again.Item.Version);
        Assert.Single(PreviewAudit(item.Item.Id));

        var cleared = await SetPreviewAsync(author, again, false);
        Assert.False(cleared.Item.IsPreview);
        Assert.Equal(["content.item_preview_set", "content.item_preview_cleared"], PreviewAudit(item.Item.Id));
        Assert.False((await ListAdminAsync(author, Class6)).Items.Single(row => row.Id == item.Item.Id).IsPreview);
    }

    [Fact]
    public async Task Preview_IsRefused_WithoutThePermission_Unpublished_Stale_OutOfScope_Archived_OrBelowAHiddenAnchor()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var published = await PublishedAsync(author, reviewer, "Class", Class6, "Published");
        var draft = await CreateAsync(author, "Class", Class6, "Draft only");
        var subject = PublishedSubject(Class6);
        var onSubject = await PublishedAsync(author, reviewer, "Subject", subject, "On a subject");
        var audit = PreviewAuditCount();

        // A version must be published (a Draft-only item cannot be a preview).
        await AssertProblemAsync(await SetPreviewRawAsync(author, draft, true), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.PreviewNotPublished);
        // A stale item token.
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Put, $"{Items}/{published.Item.Id}/preview", author,
            new SetContentPreviewRequest(true, draft.Item.Version)), HttpStatusCode.Conflict, ContentErrorCodes.VersionConflict);
        // Outside the caller's class scope: answered like a missing item.
        var outsider = await AdminAsync(Class9);
        await AssertProblemAsync(await SetPreviewRawAsync(outsider, published, true), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        // A hidden anchor (the subject is no longer published).
        Hide("subjects", subject);
        await AssertProblemAsync(await SetPreviewRawAsync(author, onSubject, true), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.AnchorNotPublished);
        // An archived item is final.
        var archivedVersion = await ActAsync(author, draft, null, "archive");
        var archived = await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{draft.Item.Id}/archive", author,
            new ArchiveContentItemRequest(archivedVersion.Item.Version)));
        await AssertProblemAsync(await SetPreviewRawAsync(author, archived, false), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.ItemArchived);
        // A missing field is unreadable (400), like an unknown one.
        await AssertProblemAsync(await _api.SendRawAsync(HttpMethod.Put, $"{Items}/{published.Item.Id}/preview", author,
            $$"""{"version":"{{published.Item.Version}}"}"""), HttpStatusCode.BadRequest, "validation.failed");
        await AssertProblemAsync(await _api.SendRawAsync(HttpMethod.Put, $"{Items}/{published.Item.Id}/preview", author,
            $$"""{"preview":true,"version":"{{published.Item.Version}}","isPreview":true}"""), HttpStatusCode.BadRequest, "validation.failed");
        // Without content.preview: 403, even with every other content permission (checked before the body is read).
        ResetPermissions();
        GrantAcademicAdmin(Permissions.ContentAuthor, Permissions.ContentReview, Permissions.ContentWithdraw);
        await AssertProblemAsync(await SetPreviewRawAsync(author, published, true), HttpStatusCode.Forbidden, "auth.forbidden");

        Assert.Equal(audit, PreviewAuditCount());
        Assert.False((await GetAsync(reviewer, published.Item.Id)).Item.IsPreview);
    }

    // ---------------------------------------------------------------- Student list and read

    [Fact]
    public async Task StudentList_HasThePublishedItemsOnly_OldestFirst_PreviewOrLocked_WithTitlesOnly()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6, Class9);
        var subject = PublishedSubject(Class6);
        var preview = await SetPreviewAsync(reviewer, await PublishedAsync(author, reviewer, "Subject", subject, "First lesson", "SECRET-PREVIEW-BODY"), true);
        var locked = await PublishedAsync(author, reviewer, "Subject", subject, "Second lesson", "SECRET-LOCKED-BODY");
        await CreateAsync(author, "Subject", subject, "Only a draft");
        var withdrawn = await PublishedAsync(author, reviewer, "Subject", subject, "Withdrawn lesson");
        await WithdrawAsync(reviewer, withdrawn);
        var student = await StudentAsync(Class6);

        using var response = await _api.SendAsync(HttpMethod.Get, $"{Mine}?anchorKind=Subject&anchorId={subject}", student, language: DefaultLanguage);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var body = await response.Content.ReadAsStringAsync();
        var list = await ReadAsync<PagedResponse<StudentContentItemResponse>>(response);

        Assert.Equal([(preview.Item.Id, "Preview", "First lesson"), (locked.Item.Id, "Locked", "Second lesson")],
            list.Items.Select(row => (row.Id, row.Access, row.Text.Title)));
        Assert.Equal(2, list.TotalCount);
        Assert.All(list.Items, row => Assert.Equal(("Subject", subject, DefaultLanguage, false), (row.AnchorKind, row.AnchorId, row.Text.Language, row.Text.IsFallback)));
        // A list never carries a body, a version, an author or review data.
        Assert.DoesNotContain("SECRET-", body, StringComparison.Ordinal);
        Assert.DoesNotContain(author.UserId.ToString(), body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Version(preview, 1).Id.ToString(), body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task StudentRead_APreviewIs200_ALockedItemIs403WithoutItsText_EverythingElseIs404()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6, Class9);
        var preview = await SetPreviewAsync(reviewer, await PublishedAsync(author, reviewer, "Class", Class6, "Free lesson", "Free **body**"), true);
        var locked = await PublishedAsync(author, reviewer, "Class", Class6, "Paid lesson", "SECRET-LOCKED-BODY");
        var draft = await CreateAsync(author, "Class", Class6, "Draft");
        var otherClass = await SetPreviewAsync(reviewer, await PublishedAsync(author, reviewer, "Class", Class9, "Class 9 lesson"), true);
        var withdrawnPreview = await SetPreviewAsync(reviewer, await PublishedAsync(author, reviewer, "Class", Class6, "Withdrawn preview"), true);
        await WithdrawAsync(reviewer, withdrawnPreview);
        var student = await StudentAsync(Class6);

        using var response = await _api.SendAsync(HttpMethod.Get, $"{Mine}/items/{preview.Item.Id}", student, language: DefaultLanguage);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var read = await ReadAsync<StudentContentItemDetailResponse>(response);
        Assert.Equal((preview.Item.Id, "Preview", "Free lesson", "Free **body**", DefaultLanguage, false, Class6),
            (read.Id, read.Access, read.Title, read.Body, read.Language, read.IsFallback, read.ClassId));
        Assert.NotNull(read.PublishedAt);

        var refusal = await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Mine}/items/{locked.Item.Id}", student), HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);
        Assert.DoesNotContain("SECRET-", refusal, StringComparison.Ordinal);
        Assert.DoesNotContain("Paid lesson", refusal, StringComparison.Ordinal);

        foreach (var hidden in new[] { draft.Item.Id, otherClass.Item.Id, withdrawnPreview.Item.Id, Guid.NewGuid() })
        {
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Mine}/items/{hidden}", student), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        }

        // A preview opens the text only: the files and the admin views stay closed to a Student.
        var assets = $"{Items}/{preview.Item.Id}/versions/{Version(preview, 1).Id}/assets";
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, assets, student), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Items}/{preview.Item.Id}", student), HttpStatusCode.Forbidden, "auth.forbidden");
    }

    [Fact]
    public async Task StudentRoutes_AreStudentOnly_AndNeedApprovedAccessAConfirmedEmailAndAVisibleAnchor()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6, Class9);
        var subject = PublishedSubject(Class6);
        var preview = await SetPreviewAsync(reviewer, await PublishedAsync(author, reviewer, "Subject", subject, "Lesson"), true);
        var list = $"{Mine}?anchorKind=Subject&anchorId={subject}";
        var read = $"{Mine}/items/{preview.Item.Id}";

        foreach (var path in new[] { list, read })
        {
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, path, caller: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
            foreach (var role in new[] { SystemRoles.SuperAdmin, SystemRoles.AcademicAdmin, SystemRoles.Marketing })
            {
                await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, path, await TestSessions.CreateAsync(factory, role)), HttpStatusCode.Forbidden, "auth.forbidden");
            }
        }

        // Another approved class, or approved access without a confirmed email: not found.
        var elsewhere = await StudentAsync(Class9);
        var unconfirmed = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.Approve(_api.Db, unconfirmed.UserId, author.UserId, Class6);
        foreach (var student in new[] { elsewhere, unconfirmed })
        {
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, list, student), HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, read, student), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        }

        // In scope: readable; once the subject is hidden, the list and the preview are gone (I-12).
        var allowed = await StudentAsync(Class6);
        Assert.Single((await ReadAsync<PagedResponse<StudentContentItemResponse>>(await _api.SendAsync(HttpMethod.Get, list, allowed))).Items);
        Assert.Equal(HttpStatusCode.OK, (await _api.SendAsync(HttpMethod.Get, read, allowed)).StatusCode);
        Hide("subjects", subject);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, list, allowed), HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, read, allowed), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);

        // Revoked access applies from the next request.
        var revoked = await StudentAsync(Class6);
        var visible = await PublishedAsync(author, reviewer, "Class", Class6, "Class lesson");
        Assert.Equal(HttpStatusCode.OK, (await _api.SendAsync(HttpMethod.Get, $"{Mine}?anchorKind=Class&anchorId={Class6}", revoked)).StatusCode);
        TestClassAccess.Revoke(_api.Db, revoked.UserId, author.UserId, Class6);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Mine}?anchorKind=Class&anchorId={Class6}", revoked), HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Mine}/items/{visible.Item.Id}", revoked), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);

        // The list's query shape is validated like every other list.
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Mine}?anchorKind=Lesson&anchorId={subject}", allowed), HttpStatusCode.BadRequest, "validation.failed");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Mine}?anchorKind=Class&anchorId={Class6}&pageSize=101", allowed), HttpStatusCode.BadRequest, "validation.failed");
    }

    [Fact]
    public async Task AnEntitlement_IsTheSecondIndependentCheck_ItUnlocksItsClassOnly_AndNeverReplacesClassAccess()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6, Class9);
        var locked = await PublishedAsync(author, reviewer, "Class", Class6, "Paid lesson", "Paid body");
        var otherClass = await PublishedAsync(author, reviewer, "Class", Class9, "Class 9 paid lesson");
        var student = await StudentAsync(Class6);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Mine}/items/{locked.Item.Id}", student), HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);

        factory.Entitlements.Grant(student.UserId, Class6);
        var read = await ReadAsync<StudentContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"{Mine}/items/{locked.Item.Id}", student));
        Assert.Equal(("Subscribed", "Paid body"), (read.Access, read.Body));
        Assert.Equal("Subscribed", (await ReadAsync<PagedResponse<StudentContentItemResponse>>(
            await _api.SendAsync(HttpMethod.Get, $"{Mine}?anchorKind=Class&anchorId={Class6}", student))).Items.Single(row => row.Id == locked.Item.Id).Access);

        // An entitlement for a class without approved access grants nothing (two independent checks).
        factory.Entitlements.Grant(student.UserId, Class9);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Mine}/items/{otherClass.Item.Id}", student), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        // Another Student of the same class gains nothing from it.
        var classmate = await StudentAsync(Class6);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{Mine}/items/{locked.Item.Id}", classmate), HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);
    }

    [Fact]
    public async Task StudentText_IsInTheInterfaceLanguage_ElseThePlatformDefault_MarkedAsAFallback()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var chapterSubject = PublishedSubject(Class6);
        var both = await SetPreviewAsync(reviewer, await PublishedAsync(author, reviewer, "Subject", chapterSubject, "Default title", "Default body",
            (OtherLanguage, "Other title", "Other body")), true);
        var defaultOnly = await SetPreviewAsync(reviewer, await PublishedAsync(author, reviewer, "Subject", chapterSubject, "Only default"), true);
        var student = await StudentAsync(Class6);

        var inOther = await ReadAsync<StudentContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"{Mine}/items/{both.Item.Id}", student, language: OtherLanguage));
        Assert.Equal(("Other title", "Other body", OtherLanguage, false), (inOther.Title, inOther.Body, inOther.Language, inOther.IsFallback));
        var fallback = await ReadAsync<StudentContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"{Mine}/items/{defaultOnly.Item.Id}", student, language: OtherLanguage));
        Assert.Equal(("Only default", DefaultLanguage, true), (fallback.Title, fallback.Language, fallback.IsFallback));

        var list = await ReadAsync<PagedResponse<StudentContentItemResponse>>(
            await _api.SendAsync(HttpMethod.Get, $"{Mine}?anchorKind=Subject&anchorId={chapterSubject}", student, language: OtherLanguage));
        Assert.Equal([("Other title", false), ("Only default", true)], list.Items.Select(row => (row.Text.Title, row.Text.IsFallback)));
    }

    [Fact]
    public async Task StudentReads_UseAFixedNumberOfQueries_WhateverTheNumberOfItems()
    {
        var (author, reviewer) = await TwoAdminsAsync(Class6);
        var small = PublishedSubject(Class6);
        var large = PublishedSubject(Class6);
        for (var index = 0; index < 2; index++)
        {
            await PublishedAsync(author, reviewer, "Subject", small, $"Small {index}");
        }

        for (var index = 0; index < 6; index++)
        {
            await PublishedAsync(author, reviewer, "Subject", large, $"Large {index}");
        }

        var student = await StudentAsync(Class6);

        async Task<int> CountAsync(Guid subject)
        {
            factory.ContentQueries.Reset();
            using var response = await _api.SendAsync(HttpMethod.Get, $"{Mine}?anchorKind=Subject&anchorId={subject}", student);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return factory.ContentQueries.Count;
        }

        var forSmall = await CountAsync(small);
        Assert.Equal(forSmall, await CountAsync(large));
        Assert.InRange(forSmall, 1, 4);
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

    private async Task<ContentItemDetailResponse> CreateAsync(
        TestSessions.SignedIn caller, string kind, Guid anchor, string title, string body = "Body", params (string Language, string Title, string Body)[] more) =>
        await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, Items, caller,
            new CreateTextNoteRequest(kind, anchor, [new(DefaultLanguage, title, body), .. more.Select(text => new TextNoteTranslationInput(text.Language, text.Title, text.Body))])),
            HttpStatusCode.Created);

    /// <summary>A new item whose version 1 is submitted by <paramref name="author"/> and published by <paramref name="reviewer"/>.</summary>
    private async Task<ContentItemDetailResponse> PublishedAsync(
        TestSessions.SignedIn author, TestSessions.SignedIn reviewer, string kind, Guid anchor, string title, string body = "Body",
        params (string Language, string Title, string Body)[] more) =>
        await ActAsync(reviewer, await ActAsync(author, await CreateAsync(author, kind, anchor, title, body, more), null, "submit"), null, "approve-and-publish");

    private async Task<ContentItemDetailResponse> ActAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, ContentVersionResponse? version, string operation)
    {
        var target = version ?? Version(item, 1);
        return await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions/{target.Id}/{operation}", caller,
            new ContentVersionActionRequest(target.Version)));
    }

    private async Task WithdrawAsync(TestSessions.SignedIn reviewer, ContentItemDetailResponse item) =>
        await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions/{Version(item, 1).Id}/withdraw", reviewer,
            new WithdrawContentRequest(Version(item, 1).Version, "Other", "Outdated.")));

    private Task<HttpResponseMessage> SetPreviewRawAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, bool preview) =>
        _api.SendAsync(HttpMethod.Put, $"{Items}/{item.Item.Id}/preview", caller, new SetContentPreviewRequest(preview, item.Item.Version));

    private async Task<ContentItemDetailResponse> SetPreviewAsync(TestSessions.SignedIn caller, ContentItemDetailResponse item, bool preview) =>
        await ReadAsync<ContentItemDetailResponse>(await SetPreviewRawAsync(caller, item, preview));

    private async Task<ContentItemDetailResponse> GetAsync(TestSessions.SignedIn caller, Guid itemId) =>
        await ReadAsync<ContentItemDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"{Items}/{itemId}", caller));

    private async Task<PagedResponse<ContentItemSummaryResponse>> ListAdminAsync(TestSessions.SignedIn caller, Guid classId) =>
        await ReadAsync<PagedResponse<ContentItemSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, $"{Items}?anchorKind=Class&anchorId={classId}&pageSize=100", caller));

    private static ContentVersionResponse Version(ContentItemDetailResponse item, int number) => item.Versions.Single(version => version.Number == number);

    private string[] PreviewAudit(Guid itemId) =>
        [.. _api.Db.Column($"SELECT action FROM audit.audit_logs WHERE entity_id = '{itemId}' AND action LIKE 'content.item_preview%' ORDER BY occurred_at, id")];

    private string PreviewAuditCount() => _api.Db.Single("SELECT count(*) FROM audit.audit_logs WHERE action LIKE 'content.item_preview%'");

    private Guid PublishedSubject(Guid classId)
    {
        var subject = _api.InsertSubject(classId, $"C2S{Random.Shared.Next(10000, 99999)}");
        _api.Db.Execute($"UPDATE academic.subjects SET status = 'Published', published_at = now(), first_published_at = now() WHERE id = '{subject}'");
        return subject;
    }

    /// <summary>The academic item is no longer visible (archived after it was published).</summary>
    private void Hide(string table, Guid id) =>
        _api.Db.Execute($"UPDATE academic.{table} SET status = 'Archived' WHERE id = '{id}'");
}

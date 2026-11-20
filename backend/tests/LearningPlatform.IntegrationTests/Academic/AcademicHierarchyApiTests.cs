using System.Net;
using System.Text.Json;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Academic;

/// <summary>Own container: these tests rewrite the academic data and the AcademicAdmin role mappings.</summary>
public sealed class AcademicHierarchyApiFactory : ContainersApiFactory;

/// <summary>
/// L1.2b: the chapter, topic and subtopic administration API against a DISPOSABLE database. The subject conventions
/// (permissions, versions, translations, lifecycle, soft delete, reorder, audit, bilingual problems) plus the parent
/// rules (no create, publish or restore under an archived parent; visibility through the ancestors; no delete with
/// children), and the review follow-ups L3 (the validation error shape) and L4 (unknown filter languages, the
/// subject's updated_at after a group-only change).
/// </summary>
public sealed class AcademicHierarchyApiTests(AcademicHierarchyApiFactory factory) : IClassFixture<AcademicHierarchyApiFactory>
{
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class11 = AcademicReferenceData.ClassId(11);

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    [Fact]
    public async Task Tree_IsCreated_WithAncestors_AndAudited()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var subject = await _api.CreateSubjectAsync(admin, Class6, NewSubject("MATH"));

        var chapter = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", new CreateAcademicNodeRequest([new("bn", "সংখ্যা", "পূর্ণসংখ্যা"), new("en", "Numbers", null)]));
        var topic = await _api.CreateChildAsync(admin, "chapters", chapter.Node.Id, "topics", NewNode("ভগ্নাংশ"));
        var subtopic = await _api.CreateChildAsync(admin, "topics", topic.Node.Id, "subtopics", NewNode("দশমিক"));

        Assert.Equal(("Chapter", subject.Node.Id, Class6, Edition, 1, "Draft"), (chapter.Node.Kind, chapter.Node.ParentId!.Value, chapter.Node.ClassId, chapter.Node.EditionId, chapter.Node.DisplayOrder, chapter.Node.Status));
        Assert.Equal(((string?)null, 0, 0), (chapter.Node.Code, chapter.Node.Groups.Count, chapter.Node.ChildCount));
        Assert.Equal(["Subject"], chapter.Ancestors.Select(a => a.Kind));
        Assert.Equal(["Subject", "Chapter", "Topic"], subtopic.Ancestors.Select(a => a.Kind));
        Assert.Equal([subject.Node.Id, chapter.Node.Id, topic.Node.Id], subtopic.Ancestors.Select(a => a.Id));
        Assert.Equal("Numbers", subtopic.Ancestors[1].Name); // the interface language (en) of the chapter
        Assert.Equal(("Subtopic", topic.Node.Id, 0), (subtopic.Node.Kind, subtopic.Node.ParentId!.Value, subtopic.Node.ChildCount));

        // The parent's child count and the location of a new item.
        var subjectNow = await ReadAsync<AcademicNodeDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/subjects/{subject.Node.Id}", admin));
        Assert.Equal(1, subjectNow.Node.ChildCount);
        using (var created = await _api.SendAsync(HttpMethod.Post, $"/api/v1/academic/chapters/{chapter.Node.Id}/topics", admin, NewNode("শতকরা")))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            Assert.StartsWith("/api/v1/academic/topics/", created.Headers.Location!.OriginalString, StringComparison.Ordinal);
        }

        var audit = _api.Db.Rows($"SELECT entity_type, metadata::text, changes::text FROM audit.audit_logs WHERE entity_id = '{topic.Node.Id}' AND action = 'academic.node_created'");
        Assert.Equal("topic", Assert.Single(audit)[0]);
        using var metadata = JsonDocument.Parse(audit[0][1]);
        Assert.Equal((chapter.Node.Id.ToString(), Class6.ToString(), "Topic"), (
            metadata.RootElement.GetProperty("parentId").GetString(),
            metadata.RootElement.GetProperty("classId").GetString(),
            metadata.RootElement.GetProperty("kind").GetString()));
    }

    [Fact]
    public async Task UnknownParentsAndItems_AreThe404OfTheirLevel()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var subject = await _api.CreateSubjectAsync(admin, Class6, NewSubject("BAN"));
        var chapter = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("অধ্যায়"));

        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/subjects/{Guid.NewGuid()}/chapters", admin), HttpStatusCode.NotFound, "academic.subject.not_found");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"/api/v1/academic/chapters/{Guid.NewGuid()}/topics", admin, NewNode("টপিক")), HttpStatusCode.NotFound, "academic.chapter.not_found");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/topics/{Guid.NewGuid()}", admin), HttpStatusCode.NotFound, "academic.topic.not_found");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/subtopics/{Guid.NewGuid()}", admin), HttpStatusCode.NotFound, "academic.subtopic.not_found");

        // A chapter id is not a topic: each level only finds its own items.
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/topics/{chapter.Node.Id}", admin), HttpStatusCode.NotFound, "academic.topic.not_found");
    }

    [Fact]
    public async Task ArchivedParent_RefusesNewChildren_PublishAndRestore()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var subject = await _api.CreateSubjectAsync(admin, Class6, NewSubject("SCI"));
        var chapter = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("অধ্যায়"));
        var topic = await _api.CreateChildAsync(admin, "chapters", chapter.Node.Id, "topics", NewNode("টপিক"));
        var archivedTopic = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "topics", topic, "archive"));
        var archivedChapter = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "chapters", chapter, "archive"));

        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"/api/v1/academic/chapters/{chapter.Node.Id}/topics", admin, NewNode("নতুন")), HttpStatusCode.UnprocessableEntity, "academic.node.parent_archived");
        await AssertProblemAsync(await _api.LifecycleAsync(admin, "topics", archivedTopic, "restore"), HttpStatusCode.UnprocessableEntity, "academic.node.parent_archived");

        // Restore the chapter first; then the topic can be restored and published.
        await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "chapters", archivedChapter, "restore"));
        var restoredTopic = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "topics", archivedTopic, "restore"));
        Assert.Equal("Draft", restoredTopic.Node.Status);
        Assert.Equal("Published", (await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "topics", restoredTopic, "publish"))).Node.Status);
        Assert.Equal("Draft", _api.Db.Single($"SELECT status FROM academic.chapters WHERE id = '{chapter.Node.Id}'")); // no cascade
    }

    [Fact]
    public async Task Visibility_RequiresEveryAncestorPublished()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var subject = await _api.CreateSubjectAsync(admin, Class6, NewSubject("GEO"));
        var chapter = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("অধ্যায়"));

        var publishedChapter = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "chapters", chapter, "publish"));
        Assert.Equal(("Published", "HiddenByAncestor"), (publishedChapter.Node.Status, publishedChapter.Node.Visibility));

        await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subjects", subject, "publish"));
        var list = await ReadAsync<PagedResponse<AcademicNodeSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/subjects/{subject.Node.Id}/chapters", admin));
        Assert.Equal("Visible", Assert.Single(list.Items).Visibility);
    }

    [Fact]
    public async Task Permissions_ManageOnly_CannotPublishOrArchivePublished()
    {
        _api.Reset();
        _api.Db.Execute($"INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{SystemRoles.AcademicAdminId}', '{Permissions.Catalog.Single(e => e.Code == Permissions.AcademicManage).Id}')");
        var editor = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        var admin = await TestSessions.CreateAsync(factory);
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.Assign(_api.Db, editor, admin.UserId, Class6); // S4.2: an AcademicAdmin needs the class (default deny)
        var subject = await _api.CreateSubjectAsync(admin, Class6, NewSubject("ART"));

        var chapter = await _api.CreateChildAsync(editor, "subjects", subject.Node.Id, "chapters", NewNode("অধ্যায়"));
        await AssertProblemAsync(await _api.LifecycleAsync(editor, "chapters", chapter, "publish"), HttpStatusCode.Forbidden, "auth.forbidden");
        var published = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "chapters", chapter, "publish"));
        await AssertProblemAsync(await _api.LifecycleAsync(editor, "chapters", published, "archive"), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await _api.LifecycleAsync(editor, "chapters", published, "unpublish"), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/chapters/{chapter.Node.Id}", student), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/chapters/{chapter.Node.Id}", null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        Assert.Equal("Published", _api.Db.Single($"SELECT status FROM academic.chapters WHERE id = '{chapter.Node.Id}'"));
    }

    [Fact]
    public async Task Translations_VersionsRequiredLanguage_AndAudit_OnEveryLevel()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var subject = await _api.CreateSubjectAsync(admin, Class6, NewSubject("HIS"));
        var chapter = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("অধ্যায়"));
        var topic = await _api.CreateChildAsync(admin, "chapters", chapter.Node.Id, "topics", NewNode("টপিক"));
        var subtopic = await _api.CreateChildAsync(admin, "topics", topic.Node.Id, "subtopics", new CreateAcademicNodeRequest([new("en", "Only English", null)]));

        foreach (var (segment, item) in new[] { ("chapters", chapter), ("topics", topic) })
        {
            var path = $"/api/v1/academic/{segment}/{item.Node.Id}/translations";
            var added = await ReadAsync<AcademicNodeDetailResponse>(await _api.SendAsync(HttpMethod.Put, $"{path}/en", admin, new SaveAcademicTranslationRequest("English", null, null)));
            var en = added.Translations.Single(t => t.LanguageCode == "en");
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Put, $"{path}/en", admin, new SaveAcademicTranslationRequest("Again", null, null)), HttpStatusCode.Conflict, "academic.node.version_conflict");
            var replaced = await ReadAsync<AcademicNodeDetailResponse>(await _api.SendAsync(HttpMethod.Put, $"{path}/en", admin, new SaveAcademicTranslationRequest("English 2", null, en.Version)));
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Put, $"{path}/en", admin, new SaveAcademicTranslationRequest("Stale", null, en.Version)), HttpStatusCode.Conflict, "academic.node.version_conflict");

            var published = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, segment, replaced, "publish"));
            var bn = published.Translations.Single(t => t.LanguageCode == "bn");
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Delete, $"{path}/bn?version={bn.Version}", admin), HttpStatusCode.UnprocessableEntity, "academic.translation.required_language");
            var enNow = published.Translations.Single(t => t.LanguageCode == "en");
            var removed = await ReadAsync<AcademicNodeDetailResponse>(await _api.SendAsync(HttpMethod.Delete, $"{path}/en?version={enNow.Version}", admin));
            Assert.Equal(["bn"], removed.Node.TranslationLanguages);

            Assert.Equal(2, _api.Db.Column($"SELECT id FROM audit.audit_logs WHERE entity_id = '{item.Node.Id}' AND action = 'academic.translation_saved'").Count);
            Assert.Single(_api.Db.Column($"SELECT id FROM audit.audit_logs WHERE entity_id = '{item.Node.Id}' AND action = 'academic.translation_removed'"));
        }

        // Publishing needs the Bangla (edition primary and platform default) translation.
        Assert.Equal(["bn"], subtopic.Node.RequiredMissing);
        await AssertProblemAsync(await _api.LifecycleAsync(admin, "subtopics", subtopic, "publish"), HttpStatusCode.UnprocessableEntity, "academic.node.translation_required");
    }

    [Fact]
    public async Task Lifecycle_DeleteAndReorder_FollowTheSubjectRules()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var subject = await _api.CreateSubjectAsync(admin, Class6, NewSubject("ENG"));
        var a = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("ক"));
        var b = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("খ"));
        var c = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("গ"));
        var topic = await _api.CreateChildAsync(admin, "chapters", a.Node.Id, "topics", NewNode("টপিক"));

        // Delete: not with children, not once published, otherwise a soft delete.
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Delete, $"/api/v1/academic/chapters/{a.Node.Id}?version={a.Node.Version}", admin), HttpStatusCode.UnprocessableEntity, "academic.node.has_children");
        var published = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "chapters", b, "publish"));
        var unpublished = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "chapters", published, "unpublish"));
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Delete, $"/api/v1/academic/chapters/{b.Node.Id}?version={unpublished.Node.Version}", admin), HttpStatusCode.UnprocessableEntity, "academic.node.previously_published");
        Assert.Equal(HttpStatusCode.NoContent, (await _api.SendAsync(HttpMethod.Delete, $"/api/v1/academic/topics/{topic.Node.Id}?version={topic.Node.Version}", admin)).StatusCode);
        Assert.Equal("true", _api.Db.Single($"SELECT is_deleted::text FROM academic.topics WHERE id = '{topic.Node.Id}'"));
        await AssertProblemAsync(await _api.LifecycleAsync(admin, "chapters", a, "unpublish"), HttpStatusCode.UnprocessableEntity, "academic.node.invalid_transition");

        // Reorder: exactly the siblings with current versions; the same order is not audited again.
        var path = $"/api/v1/academic/subjects/{subject.Node.Id}/chapters/order";
        var current = (await ReadAsync<PagedResponse<AcademicNodeSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/subjects/{subject.Node.Id}/chapters", admin))).Items;
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Put, path, admin, new ReorderAcademicNodesRequest(current.Take(2).Select(i => new AcademicReorderItem(i.Id, i.Version)).ToArray())), HttpStatusCode.Conflict, "academic.reorder.siblings_mismatch");
        var reversed = current.Reverse().Select(i => new AcademicReorderItem(i.Id, i.Version)).ToArray();
        var reordered = await ReadAsync<PagedResponse<AcademicNodeSummaryResponse>>(await _api.SendAsync(HttpMethod.Put, path, admin, new ReorderAcademicNodesRequest(reversed)));
        Assert.Equal([c.Node.Id, b.Node.Id, a.Node.Id], reordered.Items.Select(i => i.Id));
        Assert.Equal([1, 2, 3], reordered.Items.Select(i => i.DisplayOrder));
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Put, path, admin, new ReorderAcademicNodesRequest(reversed)), HttpStatusCode.Conflict, "academic.node.version_conflict");
        var audit = _api.Db.Rows($"SELECT entity_type, metadata::text FROM audit.audit_logs WHERE entity_id = '{subject.Node.Id}' AND action = 'academic.children_reordered'");
        Assert.Equal("subject", Assert.Single(audit)[0]);
        using (var reorderMetadata = JsonDocument.Parse(audit[0][1]))
        {
            Assert.Equal(("Chapter", 3), (reorderMetadata.RootElement.GetProperty("childKind").GetString(), reorderMetadata.RootElement.GetProperty("count").GetInt32()));
        }

        Assert.Equal(HttpStatusCode.OK, (await _api.SendAsync(HttpMethod.Put, path, admin, new ReorderAcademicNodesRequest(reordered.Items.Select(i => new AcademicReorderItem(i.Id, i.Version)).ToArray()))).StatusCode);
        Assert.Single(_api.Db.Column($"SELECT id FROM audit.audit_logs WHERE entity_id = '{subject.Node.Id}' AND action = 'academic.children_reordered'"));
    }

    [Fact]
    public async Task ChildList_PagesFiltersAndLimit()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var subject = await _api.CreateSubjectAsync(admin, Class6, NewSubject("ICT"));
        var chapter = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("অধ্যায়"));
        var first = await _api.CreateChildAsync(admin, "chapters", chapter.Node.Id, "topics", new CreateAcademicNodeRequest([new("bn", "এক", null), new("en", "One", null)]));
        await _api.CreateChildAsync(admin, "chapters", chapter.Node.Id, "topics", NewNode("দুই"));
        await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "topics", first, "publish"));
        var path = $"/api/v1/academic/chapters/{chapter.Node.Id}/topics";

        var page = await ReadAsync<PagedResponse<AcademicNodeSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, $"{path}?page=2&pageSize=1", admin));
        Assert.Equal((2, 2, "দুই"), (page.TotalCount, page.TotalPages, page.Items.Single().Name));
        Assert.Equal(["One"], (await ReadAsync<PagedResponse<AcademicNodeSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, $"{path}?status=Published", admin))).Items.Select(i => i.Name));
        Assert.Equal(["দুই"], (await ReadAsync<PagedResponse<AcademicNodeSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, $"{path}?missingLanguage=en", admin))).Items.Select(i => i.Name));

        _api.Db.Execute($"INSERT INTO academic.topics (id, chapter_id, display_order, created_at) SELECT gen_random_uuid(), '{chapter.Node.Id}', n + 2, now() FROM generate_series(1, 98) AS n");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, path, admin, NewNode("অতিরিক্ত")), HttpStatusCode.UnprocessableEntity, "academic.node.child_limit_reached");
        Assert.Equal("100", _api.Db.Single($"SELECT count(*) FROM academic.topics WHERE chapter_id = '{chapter.Node.Id}'"));
    }

    // ---- L1.2b.1: owner Rules A (any Archived ancestor) and B (reorder under an Archived parent) ----

    [Fact]
    public async Task RuleA_Create_IsRefused_BelowAnArchivedParent_OrAnyArchivedAncestor_OnEveryLevel()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var tree = await BuildTreeAsync(admin);
        var archivedSubject = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subjects", tree.Subject, "archive"));
        var before = Snapshot();
        var audits = AcademicAuditCount();

        // Immediate parent Archived (subject → chapter) and higher ancestors Archived (chapter and topic are Draft).
        foreach (var (parentSegment, parentId, childSegment) in new[]
        {
            ("subjects", tree.Subject.Node.Id, "chapters"),
            ("chapters", tree.Chapter.Node.Id, "topics"),
            ("topics", tree.Topic.Node.Id, "subtopics"),
        })
        {
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"/api/v1/academic/{parentSegment}/{parentId}/{childSegment}", admin, NewNode("নতুন")),
                HttpStatusCode.UnprocessableEntity, "academic.node.parent_archived");
        }

        Assert.Equal(before, Snapshot());
        Assert.Equal(audits, AcademicAuditCount());

        // A Draft topic directly under an Archived chapter (subject not Archived) is refused too.
        await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subjects", archivedSubject, "restore"));
        var chapter = await ReadAsync<AcademicNodeDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/chapters/{tree.Chapter.Node.Id}", admin));
        await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "chapters", chapter, "archive"));
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Post, $"/api/v1/academic/topics/{tree.Topic.Node.Id}/subtopics", admin, NewNode("নতুন")),
            HttpStatusCode.UnprocessableEntity, "academic.node.parent_archived");
    }

    [Fact]
    public async Task RuleA_PublishAndRestore_AreRefused_BelowAnyArchivedAncestor_AndWorkAgainAfterRestoringIt()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var tree = await BuildTreeAsync(admin);
        var archivedSubtopic = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subtopics", tree.Subtopic, "archive"));
        var archivedSubject = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subjects", tree.Subject, "archive"));
        var before = Snapshot();
        var audits = AcademicAuditCount();

        // The chapter's parent is Archived; the topic's grandparent; the subtopic's great-grandparent.
        await AssertProblemAsync(await _api.LifecycleAsync(admin, "chapters", tree.Chapter, "publish"), HttpStatusCode.UnprocessableEntity, "academic.node.parent_archived");
        await AssertProblemAsync(await _api.LifecycleAsync(admin, "topics", tree.Topic, "publish"), HttpStatusCode.UnprocessableEntity, "academic.node.parent_archived");
        await AssertProblemAsync(await _api.LifecycleAsync(admin, "subtopics", archivedSubtopic, "restore"), HttpStatusCode.UnprocessableEntity, "academic.node.parent_archived");

        Assert.Equal(before, Snapshot());
        Assert.Equal(audits, AcademicAuditCount());

        // Allowed again once no ancestor is Archived (the subject is Draft: not a restriction).
        await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subjects", archivedSubject, "restore"));
        var restored = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subtopics", archivedSubtopic, "restore"));
        var publishedTopic = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "topics", tree.Topic, "publish"));
        Assert.Equal(("Draft", "Published", "HiddenByAncestor"), (restored.Node.Status, publishedTopic.Node.Status, publishedTopic.Node.Visibility));
    }

    [Fact]
    public async Task RuleA_SubtopicPublish_AndChapterAndTopicRestore_AreRefused_BelowAnArchivedAncestor()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);

        // Tree 1: the chapter and then the subject are Archived; the topic and subtopic stay Draft.
        var first = await BuildTreeAsync(admin);
        var archivedChapter = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "chapters", first.Chapter, "archive"));
        var archivedSubject1 = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subjects", first.Subject, "archive"));

        // Tree 2: the topic and then the subject are Archived; the chapter stays Draft (only the grandparent blocks).
        var second = await BuildTreeAsync(admin);
        var archivedTopic = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "topics", second.Topic, "archive"));
        var archivedSubject2 = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subjects", second.Subject, "archive"));

        var before = Snapshot();
        var audits = AcademicAuditCount();

        // A subtopic whose parent topic is Draft but whose chapter and subject are Archived.
        await AssertProblemAsync(await _api.LifecycleAsync(admin, "subtopics", first.Subtopic, "publish"), HttpStatusCode.UnprocessableEntity, "academic.node.parent_archived");
        // A chapter under an Archived subject.
        await AssertProblemAsync(await _api.LifecycleAsync(admin, "chapters", archivedChapter, "restore"), HttpStatusCode.UnprocessableEntity, "academic.node.parent_archived");
        // A topic whose parent chapter is Draft but whose subject is Archived.
        await AssertProblemAsync(await _api.LifecycleAsync(admin, "topics", archivedTopic, "restore"), HttpStatusCode.UnprocessableEntity, "academic.node.parent_archived");

        Assert.Equal(before, Snapshot());
        Assert.Equal(audits, AcademicAuditCount());

        // Allowed again once no ancestor is Archived.
        await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subjects", archivedSubject1, "restore"));
        await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subjects", archivedSubject2, "restore"));
        var restoredChapter = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "chapters", archivedChapter, "restore"));
        var restoredTopic = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "topics", archivedTopic, "restore"));
        var publishedSubtopic = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subtopics", first.Subtopic, "publish"));
        Assert.Equal(("Draft", "Draft", "Published"), (restoredChapter.Node.Status, restoredTopic.Node.Status, publishedSubtopic.Node.Status));
    }

    [Fact]
    public async Task RuleB_Reorder_IsRefused_UnderAnArchivedDirectParent_ButNotBecauseOfAHigherAncestor()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var subject = await _api.CreateSubjectAsync(admin, Class6, NewSubject("ORD"));
        var chapterA = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("ক"));
        var chapterB = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("খ"));
        var topicA = await _api.CreateChildAsync(admin, "chapters", chapterA.Node.Id, "topics", NewNode("এক"));
        var topicB = await _api.CreateChildAsync(admin, "chapters", chapterA.Node.Id, "topics", NewNode("দুই"));
        var archivedSubject = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subjects", subject, "archive"));
        var before = Snapshot();
        var audits = AcademicAuditCount();

        // Direct parent Archived: refused.
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Put, $"/api/v1/academic/subjects/{subject.Node.Id}/chapters/order", admin,
            new ReorderAcademicNodesRequest([new(chapterB.Node.Id, chapterB.Node.Version), new(chapterA.Node.Id, chapterA.Node.Version)])),
            HttpStatusCode.UnprocessableEntity, "academic.node.parent_archived");
        Assert.Equal(before, Snapshot());
        Assert.Equal(audits, AcademicAuditCount());

        // Only a higher ancestor (the subject) is Archived; the direct parent (chapter A) is Draft: allowed.
        var reordered = await ReadAsync<PagedResponse<AcademicNodeSummaryResponse>>(await _api.SendAsync(HttpMethod.Put, $"/api/v1/academic/chapters/{chapterA.Node.Id}/topics/order", admin,
            new ReorderAcademicNodesRequest([new(topicB.Node.Id, topicB.Node.Version), new(topicA.Node.Id, topicA.Node.Version)])));
        Assert.Equal([topicB.Node.Id, topicA.Node.Id], reordered.Items.Select(item => item.Id));

        // After restoring the subject its chapters can be reordered again.
        await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subjects", archivedSubject, "restore"));
        Assert.Equal(HttpStatusCode.OK, (await _api.SendAsync(HttpMethod.Put, $"/api/v1/academic/subjects/{subject.Node.Id}/chapters/order", admin,
            new ReorderAcademicNodesRequest([new(chapterB.Node.Id, chapterB.Node.Version), new(chapterA.Node.Id, chapterA.Node.Version)]))).StatusCode);
    }

    private sealed record Tree(AcademicNodeDetailResponse Subject, AcademicNodeDetailResponse Chapter, AcademicNodeDetailResponse Topic, AcademicNodeDetailResponse Subtopic);

    private async Task<Tree> BuildTreeAsync(TestSessions.SignedIn admin)
    {
        var subject = await _api.CreateSubjectAsync(admin, Class6, NewSubject($"T{Guid.NewGuid():N}"[..10]));
        var chapter = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("অধ্যায়"));
        var topic = await _api.CreateChildAsync(admin, "chapters", chapter.Node.Id, "topics", NewNode("টপিক"));
        var subtopic = await _api.CreateChildAsync(admin, "topics", topic.Node.Id, "subtopics", NewNode("সাব-টপিক"));
        return new Tree(subject, chapter, topic, subtopic);
    }

    private int AcademicAuditCount() =>
        int.Parse(_api.Db.Single("SELECT count(*) FROM audit.audit_logs WHERE action LIKE 'academic.%'"), System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Every academic row with its status, order, deletion flag and version, and every translation.</summary>
    private List<string> Snapshot() => _api.Db.Column(
        """
        SELECT 's|' || id || '|' || status || '|' || display_order || '|' || is_deleted || '|' || xmin FROM academic.subjects
        UNION ALL SELECT 'c|' || id || '|' || status || '|' || display_order || '|' || is_deleted || '|' || xmin FROM academic.chapters
        UNION ALL SELECT 't|' || id || '|' || status || '|' || display_order || '|' || is_deleted || '|' || xmin FROM academic.topics
        UNION ALL SELECT 'u|' || id || '|' || status || '|' || display_order || '|' || is_deleted || '|' || xmin FROM academic.subtopics
        UNION ALL SELECT 'tr|' || chapter_id || '|' || language_code FROM academic.chapter_translations
        UNION ALL SELECT 'tr|' || topic_id || '|' || language_code FROM academic.topic_translations
        UNION ALL SELECT 'tr|' || subtopic_id || '|' || language_code FROM academic.subtopic_translations
        ORDER BY 1
        """);

    // ---- L3: validation error shape ----

    [Fact]
    public async Task ValidationErrors_HaveTheErrorsMap_ForBodyQueryAndRoute()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var subject = await _api.CreateSubjectAsync(admin, Class6, NewSubject("PHY"));
        var chapter = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("অধ্যায়"));

        var cases = new (HttpMethod Method, string Path, object? Body, string Field)[]
        {
            (HttpMethod.Post, $"/api/v1/academic/classes/{Class6}/subjects", NewSubject("bad code"), "code"),
            (HttpMethod.Post, $"/api/v1/academic/subjects/{subject.Node.Id}/chapters", new CreateAcademicNodeRequest([]), "translations"),
            (HttpMethod.Put, $"/api/v1/academic/subjects/{subject.Node.Id}/translations/fr", new SaveAcademicTranslationRequest("Physique", null, null), "languageCode"),
            (HttpMethod.Put, $"/api/v1/academic/chapters/{chapter.Node.Id}/translations/xx", new SaveAcademicTranslationRequest("X", null, null), "languageCode"),
            (HttpMethod.Delete, $"/api/v1/academic/chapters/{chapter.Node.Id}/translations/bn", null, "version"),
            (HttpMethod.Get, $"/api/v1/academic/classes/{Class6}/subjects?missingLanguage=xx", null, "missingLanguage"),
            (HttpMethod.Get, $"/api/v1/academic/subjects/{subject.Node.Id}/chapters?missingLanguage=fr", null, "missingLanguage"),
        };

        foreach (var (method, path, body, field) in cases)
        {
            foreach (var language in new[] { "en", "bn" })
            {
                var json = await AssertProblemAsync(await _api.SendAsync(method, path, admin, body, language), HttpStatusCode.BadRequest, "validation.failed");
                using var problem = JsonDocument.Parse(json);
                var errors = problem.RootElement.GetProperty("errors");
                Assert.True(errors.TryGetProperty(field, out var messages), $"{method} {path}: no '{field}' in {json}");
                Assert.True(messages.GetArrayLength() > 0);
                Assert.False(string.IsNullOrWhiteSpace(problem.RootElement.GetProperty("title").GetString()));
            }
        }

        Assert.Single(_api.Db.Column($"SELECT id FROM academic.chapters WHERE subject_id = '{subject.Node.Id}'"));
    }

    // ---- L4 ----

    [Fact]
    public async Task GroupOnlyChange_WritesTheSubjectRow_UpdatedAtAndByAndVersion()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var subject = await _api.CreateSubjectAsync(admin, Class11, NewSubject("BIO") with { Groups = ["Science"] });
        Assert.Equal("<null>|<null>", _api.Db.Single($"SELECT coalesce(updated_at::text, '<null>') || '|' || coalesce(updated_by::text, '<null>') FROM academic.subjects WHERE id = '{subject.Node.Id}'"));

        var updated = await ReadAsync<AcademicNodeDetailResponse>(await _api.SendAsync(HttpMethod.Put, $"/api/v1/academic/subjects/{subject.Node.Id}", admin,
            new UpdateSubjectRequest("BIO", ["Science", "Humanities"], subject.Node.Version)));

        Assert.NotEqual(subject.Node.Version, updated.Node.Version);
        Assert.NotNull(updated.Node.UpdatedAt);
        Assert.Equal(admin.UserId.ToString(), _api.Db.Single($"SELECT updated_by::text FROM academic.subjects WHERE id = '{subject.Node.Id}' AND updated_at IS NOT NULL"));
    }
}

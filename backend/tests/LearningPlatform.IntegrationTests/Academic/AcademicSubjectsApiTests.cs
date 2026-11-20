using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LearningPlatform.API.Resources;
using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace LearningPlatform.IntegrationTests.Academic;

/// <summary>Own container: these tests rewrite the academic data and the AcademicAdmin role mappings.</summary>
public sealed class AcademicSubjectsApiFactory : ContainersApiFactory;

/// <summary>
/// L1.2a: the subject administration API against a DISPOSABLE database (Testcontainers; never the owner's database).
/// Authorization (401, 403 per permission, the publish/archive combination), validation, the L1-B business rules,
/// versions (xmin), lifecycle, soft delete, reorder, paging and filters, bilingual ProblemDetails and the audit events.
/// Every test starts from no subjects and no AcademicAdmin mappings.
/// </summary>
public sealed class AcademicSubjectsApiTests(AcademicSubjectsApiFactory factory) : IClassFixture<AcademicSubjectsApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Guid Edition = AcademicReferenceData.InitialEditionId;
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);
    private static readonly Guid Class11 = AcademicReferenceData.ClassId(11);

    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    // ---- Authorization -----------------------------------------------------------------------------------------

    [Fact]
    public async Task WithoutASession_Is401()
    {
        Reset();

        await AssertProblemAsync(await SendAsync(HttpMethod.Get, $"/api/v1/academic/classes/{Class6}/subjects", null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await AssertProblemAsync(await SendAsync(HttpMethod.Get, "/api/v1/academic/classes", null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    public async Task WithoutAcademicManage_Is403_AndNothingIsWritten(string role)
    {
        Reset();
        var caller = await TestSessions.CreateAsync(factory, role);

        await AssertProblemAsync(await SendAsync(HttpMethod.Get, "/api/v1/academic/editions", caller), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await SendAsync(HttpMethod.Get, $"/api/v1/academic/classes/{Class6}/subjects", caller), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await CreateRawAsync(caller, Class6, NewSubject("BAN")), HttpStatusCode.Forbidden, "auth.forbidden");
        Assert.Equal("0", _db.Single("SELECT count(*) FROM academic.subjects"));
    }

    [Fact]
    public async Task AcademicAdmin_WithManageOnly_EditsButCannotPublish_OrArchiveAPublishedSubject()
    {
        Reset();
        Grant(Permissions.AcademicManage);
        var editor = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        var admin = await TestSessions.CreateAsync(factory);
        TestClassAccess.Assign(_db, editor, admin.UserId, Class6); // S4.2: an AcademicAdmin needs the class (default deny)

        var created = await CreateAsync(editor, Class6, NewSubject("MATH"));
        var updated = await ReadAsync<AcademicNodeDetailResponse>(await SendAsync(HttpMethod.Put, $"/api/v1/academic/subjects/{created.Node.Id}", editor,
            new UpdateSubjectRequest("MATH-1", [], created.Node.Version)));
        await AssertProblemAsync(await LifecycleAsync(editor, updated, "publish"), HttpStatusCode.Forbidden, "auth.forbidden");
        Assert.Equal("Draft", _db.Single($"SELECT status FROM academic.subjects WHERE id = '{created.Node.Id}'"));

        var published = await ReadAsync<AcademicNodeDetailResponse>(await LifecycleAsync(admin, updated, "publish"));
        await AssertProblemAsync(await LifecycleAsync(editor, published, "archive"), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await LifecycleAsync(editor, published, "unpublish"), HttpStatusCode.Forbidden, "auth.forbidden");
        Assert.Equal("Published", _db.Single($"SELECT status FROM academic.subjects WHERE id = '{created.Node.Id}'"));

        // A Draft subject can be archived with academic.manage alone.
        var draft = await CreateAsync(editor, Class6, NewSubject("ART"));
        Assert.Equal("Archived", (await ReadAsync<AcademicNodeDetailResponse>(await LifecycleAsync(editor, draft, "archive"))).Node.Status);
    }

    [Fact]
    public async Task AcademicAdmin_WithBothPermissions_PublishesAndArchivesPublished()
    {
        Reset();
        Grant(Permissions.AcademicManage);
        Grant(Permissions.AcademicPublish);
        var editor = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        var admin = await TestSessions.CreateAsync(factory);
        TestClassAccess.Assign(_db, editor, admin.UserId, Class6); // S4.2: an AcademicAdmin needs the class (default deny)

        var created = await CreateAsync(editor, Class6, NewSubject("SCI"));
        var published = await ReadAsync<AcademicNodeDetailResponse>(await LifecycleAsync(editor, created, "publish"));
        var archived = await ReadAsync<AcademicNodeDetailResponse>(await LifecycleAsync(editor, published, "archive"));

        Assert.Equal(("Published", "Archived"), (published.Node.Status, archived.Node.Status));
    }

    // ---- Create and read ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Create_ReturnsTheDraft_WithLocation_AndIsAudited()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);

        using var response = await CreateRawAsync(admin, Class9, new CreateSubjectRequest(Edition, " phy ", ["Science"],
            [new("bn", "  পদার্থবিজ্ঞান ", "গতি ও শক্তি"), new("en", "Physics", null)]));
        var detail = await ReadAsync<AcademicNodeDetailResponse>(response, HttpStatusCode.Created);

        Assert.Equal($"/api/v1/academic/subjects/{detail.Node.Id}", response.Headers.Location!.AbsolutePath);
        Assert.Equal(("Subject", "PHY", 1, "Draft", "NotPublished"), (detail.Node.Kind, detail.Node.Code, detail.Node.DisplayOrder, detail.Node.Status, detail.Node.Visibility));
        Assert.Equal((Class9, Edition, (Guid?)null), (detail.Node.ClassId, detail.Node.EditionId, detail.Node.ParentId));
        Assert.Equal(["Science"], detail.Node.Groups);
        Assert.Equal(("Physics", "en", false), (detail.Node.Name, detail.Node.NameLanguage, detail.Node.IsNameFallback));
        Assert.Equal(["bn", "en"], detail.Node.TranslationLanguages);
        Assert.Empty(detail.Node.MissingLanguages);
        Assert.Empty(detail.Node.RequiredMissing);
        Assert.Equal(["পদার্থবিজ্ঞান", "Physics"], detail.Translations.Select(t => t.Name));
        Assert.True(uint.TryParse(detail.Node.Version, out _));
        Assert.Empty(detail.Ancestors);

        var audit = Audit(detail.Node.Id, "academic.node_created").Single();
        Assert.Equal(("subject", admin.UserId.ToString(), "SuperAdmin", "Success"), (audit[0], audit[1], audit[2], audit[3]));
        using var changes = JsonDocument.Parse(audit[4]);
        Assert.Equal("PHY", changes.RootElement.GetProperty("subjectCode").GetString());
        Assert.Equal(["Science"], changes.RootElement.GetProperty("groups").EnumerateArray().Select(e => e.GetString()));
        using var metadata = JsonDocument.Parse(audit[5]);
        Assert.Equal(Class9.ToString(), metadata.RootElement.GetProperty("classId").GetString());
    }

    [Fact]
    public async Task Name_FollowsTheInterfaceLanguage_ThenThePlatformDefault()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var created = await CreateAsync(admin, Class6, new CreateSubjectRequest(Edition, "BAN", [], [new("bn", "বাংলা", null)]));

        var english = await ReadAsync<AcademicNodeDetailResponse>(await SendAsync(HttpMethod.Get, $"/api/v1/academic/subjects/{created.Node.Id}", admin, language: "en"));
        var bangla = await ReadAsync<AcademicNodeDetailResponse>(await SendAsync(HttpMethod.Get, $"/api/v1/academic/subjects/{created.Node.Id}", admin, language: "bn"));

        Assert.Equal(("বাংলা", "bn", true), (english.Node.Name, english.Node.NameLanguage, english.Node.IsNameFallback));
        Assert.Equal(["en"], english.Node.MissingLanguages);
        Assert.Empty(english.Node.RequiredMissing); // only Bangla (edition primary + platform default) is required
        Assert.Equal(("বাংলা", false), (bangla.Node.Name, bangla.Node.IsNameFallback));
    }

    public static TheoryData<string, string> InvalidCreates => new()
    {
        { "no translations", JsonSerializer.Serialize(new CreateSubjectRequest(Edition, "BAN", [], []), Json) },
        { "invalid code", JsonSerializer.Serialize(new CreateSubjectRequest(Edition, "BAN 1", [], [new("bn", "বাংলা", null)]), Json) },
        { "unknown group", JsonSerializer.Serialize(new CreateSubjectRequest(Edition, "BAN", ["Arts"], [new("bn", "বাংলা", null)]), Json) },
        { "duplicate group", JsonSerializer.Serialize(new CreateSubjectRequest(Edition, "BAN", ["Science", "Science"], [new("bn", "বাংলা", null)]), Json) },
        { "language not enabled", JsonSerializer.Serialize(new CreateSubjectRequest(Edition, "BAN", [], [new("fr", "Bengali", null)]), Json) },
        { "duplicate language", JsonSerializer.Serialize(new CreateSubjectRequest(Edition, "BAN", [], [new("bn", "ক", null), new("bn", "খ", null)]), Json) },
        { "blank name", JsonSerializer.Serialize(new CreateSubjectRequest(Edition, "BAN", [], [new("bn", "   ", null)]), Json) },
        { "name too long", JsonSerializer.Serialize(new CreateSubjectRequest(Edition, "BAN", [], [new("bn", new string('ক', 201), null)]), Json) },
        { "no edition", JsonSerializer.Serialize(new CreateSubjectRequest(Guid.Empty, "BAN", [], [new("bn", "বাংলা", null)]), Json) },
    };

    [Theory]
    [MemberData(nameof(InvalidCreates))]
    public async Task Create_WithAnInvalidBody_Is400_AndWritesNothing(string description, string body)
    {
        Reset();
        Assert.False(string.IsNullOrEmpty(description));
        var admin = await TestSessions.CreateAsync(factory);

        await AssertProblemAsync(await SendRawAsync(HttpMethod.Post, $"/api/v1/academic/classes/{Class9}/subjects", admin, body), HttpStatusCode.BadRequest, "validation.failed");
        Assert.Equal("0", _db.Single("SELECT count(*) FROM academic.subjects"));
    }

    [Fact]
    public async Task Create_BusinessRules_ClassEditionGroupsCodeAndLimit()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);

        await AssertProblemAsync(await CreateRawAsync(admin, Guid.NewGuid(), NewSubject("BAN")), HttpStatusCode.NotFound, "academic.class.not_found");
        await AssertProblemAsync(await CreateRawAsync(admin, Class6, NewSubject("BAN") with { EditionId = Guid.NewGuid() }), HttpStatusCode.NotFound, "academic.edition.not_found");
        await AssertProblemAsync(await CreateRawAsync(admin, Class6, NewSubject("PHY") with { Groups = ["Science"] }), HttpStatusCode.UnprocessableEntity, "academic.subject.groups_not_allowed");

        await CreateAsync(admin, Class6, NewSubject("BAN"));
        await AssertProblemAsync(await CreateRawAsync(admin, Class6, NewSubject("ban")), HttpStatusCode.Conflict, "academic.subject.code_taken");
        await CreateAsync(admin, Class9, NewSubject("BAN")); // the same code in another class

        _db.Execute($"INSERT INTO academic.subjects (id, edition_id, class_id, code, display_order, created_at) " +
            $"SELECT gen_random_uuid(), '{Edition}', '{Class11}', 'S' || n, n, now() FROM generate_series(1, 100) AS n");
        await AssertProblemAsync(await CreateRawAsync(admin, Class11, NewSubject("EXTRA")), HttpStatusCode.UnprocessableEntity, "academic.node.child_limit_reached");
        Assert.Equal("2", _db.Single($"SELECT count(*) FROM academic.subjects WHERE class_id IN ('{Class6}', '{Class9}')"));
    }

    [Fact]
    public async Task Problems_AreLocalized_TheCodeNeverChanges()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        await CreateAsync(admin, Class6, NewSubject("BAN"));

        var english = await AssertProblemAsync(await CreateRawAsync(admin, Class6, NewSubject("BAN"), "en"), HttpStatusCode.Conflict, "academic.subject.code_taken");
        var bangla = await AssertProblemAsync(await CreateRawAsync(admin, Class6, NewSubject("BAN"), "bn"), HttpStatusCode.Conflict, "academic.subject.code_taken");

        Assert.Contains("Code already used", english, StringComparison.Ordinal);
        Assert.Contains("কোড ইতিমধ্যে ব্যবহৃত", bangla, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryAcademicErrorCode_HasATitleAndDetail_InEnglishAndBangla()
    {
        var localizer = factory.Services.GetRequiredService<IStringLocalizer<ErrorMessages>>();
        var original = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var culture in new[] { "en", "bn" })
            {
                CultureInfo.CurrentUICulture = new CultureInfo(culture);
                foreach (var code in AcademicErrorCodes.All)
                {
                    Assert.False(localizer[$"{code}.title"].ResourceNotFound, $"{culture}: {code}.title");
                    Assert.False(localizer[$"{code}.detail"].ResourceNotFound, $"{culture}: {code}.detail");
                }
            }

            CultureInfo.CurrentUICulture = new CultureInfo("bn");
            var bangla = localizer[$"{AcademicErrorCodes.SubjectNotFound}.detail"].Value;
            CultureInfo.CurrentUICulture = new CultureInfo("en");
            Assert.NotEqual(bangla, localizer[$"{AcademicErrorCodes.SubjectNotFound}.detail"].Value);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public async Task Get_UnknownOrDeleted_Is404()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var created = await CreateAsync(admin, Class6, NewSubject("BAN"));
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/api/v1/academic/subjects/{created.Node.Id}?version={created.Node.Version}", admin)).StatusCode);

        await AssertProblemAsync(await SendAsync(HttpMethod.Get, $"/api/v1/academic/subjects/{created.Node.Id}", admin), HttpStatusCode.NotFound, "academic.subject.not_found");
        await AssertProblemAsync(await SendAsync(HttpMethod.Get, $"/api/v1/academic/subjects/{Guid.NewGuid()}", admin), HttpStatusCode.NotFound, "academic.subject.not_found");
        await AssertProblemAsync(await SendAsync(HttpMethod.Get, $"/api/v1/academic/classes/{Guid.NewGuid()}/subjects", admin), HttpStatusCode.NotFound, "academic.class.not_found");
    }

    // ---- List ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task List_PagesInDisplayOrder_AndFilters()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var phy = await CreateAsync(admin, Class11, NewSubject("PHY") with { Groups = ["Science"] });
        var acc = await CreateAsync(admin, Class11, new CreateSubjectRequest(Edition, "ACC", ["BusinessStudies"], [new("bn", "হিসাববিজ্ঞান", null), new("en", "Accounting", null)]));
        var ban = await CreateAsync(admin, Class11, NewSubject("BAN"));
        await LifecycleAsync(admin, acc, "publish");

        var page1 = await ListAsync(admin, Class11, "page=1&pageSize=2");
        var page2 = await ListAsync(admin, Class11, "page=2&pageSize=2");

        Assert.Equal((3, 2, 1, 2), (page1.TotalCount, page1.Items.Count, page1.Page, page1.TotalPages));
        Assert.Equal(["PHY", "ACC", "BAN"], page1.Items.Concat(page2.Items).Select(item => item.Code));
        Assert.Equal([1, 2, 3], page1.Items.Concat(page2.Items).Select(item => item.DisplayOrder));
        Assert.Equal(["ACC"], (await ListAsync(admin, Class11, "status=Published")).Items.Select(item => item.Code));
        Assert.Equal(["PHY"], (await ListAsync(admin, Class11, "group=Science")).Items.Select(item => item.Code));
        Assert.Equal(["PHY", "BAN"], (await ListAsync(admin, Class11, "missingLanguage=en")).Items.Select(item => item.Code));
        Assert.Equal(3, (await ListAsync(admin, Class11, $"editionId={Edition}")).TotalCount);
        Assert.Equal(0, (await ListAsync(admin, Class11, $"editionId={Guid.NewGuid()}")).TotalCount);
        Assert.Equal(0, (await ListAsync(admin, Class6, string.Empty)).TotalCount);
        Assert.Equal(new[] { phy.Node.Id, acc.Node.Id, ban.Node.Id }, (await ListAsync(admin, Class11, string.Empty)).Items.Select(item => item.Id));

        foreach (var invalid in new[] { "page=0", "pageSize=101", "status=Hidden", "group=Arts" })
        {
            await AssertProblemAsync(await SendAsync(HttpMethod.Get, $"/api/v1/academic/classes/{Class11}/subjects?{invalid}", admin), HttpStatusCode.BadRequest, "validation.failed");
        }
    }

    [Fact]
    public async Task ClassesAndEditions_AreListed_WithSubjectCounts()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var draft = await CreateAsync(admin, Class9, NewSubject("BAN"));
        var other = await CreateAsync(admin, Class9, NewSubject("ENG"));
        await LifecycleAsync(admin, other, "publish");
        Assert.NotNull(draft);

        var classes = await ReadAsync<PagedResponse<ClassSummaryResponse>>(await SendAsync(HttpMethod.Get, "/api/v1/academic/classes", admin));
        var editions = await ReadAsync<PagedResponse<CurriculumEditionResponse>>(await SendAsync(HttpMethod.Get, "/api/v1/academic/editions", admin));

        Assert.Equal([5, 6, 7, 8, 9, 10, 11, 12], classes.Items.Select(item => item.Grade));
        Assert.Equal([false, false, false, false, true, true, true, true], classes.Items.Select(item => item.SupportsGroups));
        Assert.Equal(new SubjectCountsResponse(1, 1, 0), classes.Items.Single(item => item.Id == Class9).SubjectCounts);
        var edition = Assert.Single(editions.Items);
        Assert.Equal(("NCTB-BN-INITIAL", "BanglaVersion", "bn", true, (string?)null), (edition.Code, edition.Stream, edition.PrimaryLanguageCode, edition.IsProvisional, edition.OfficialTitle));
    }

    // ---- Update ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Update_CodeAndGroups_StaleVersion_NoChange_AndArchived()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var created = await CreateAsync(admin, Class11, NewSubject("ICT") with { Groups = ["Science", "Humanities"] });
        var path = $"/api/v1/academic/subjects/{created.Node.Id}";

        // A group-only change replaces the assignment rows exactly and changes the subject's version.
        var regrouped = await ReadAsync<AcademicNodeDetailResponse>(await SendAsync(HttpMethod.Put, path, admin, new UpdateSubjectRequest("ICT", ["BusinessStudies", "Science"], created.Node.Version)));
        Assert.Equal(["Science", "BusinessStudies"], regrouped.Node.Groups);
        Assert.Equal(["BusinessStudies", "Science"], _db.Column($"SELECT group_code FROM academic.subject_groups WHERE subject_id = '{created.Node.Id}' ORDER BY group_code"));
        Assert.NotEqual(created.Node.Version, regrouped.Node.Version);

        // The old version is refused; nothing changes.
        await AssertProblemAsync(await SendAsync(HttpMethod.Put, path, admin, new UpdateSubjectRequest("ICT", [], created.Node.Version)), HttpStatusCode.Conflict, "academic.node.version_conflict");
        Assert.Equal("2", _db.Single($"SELECT count(*) FROM academic.subject_groups WHERE subject_id = '{created.Node.Id}'"));

        // No change: no write, no audit.
        var same = await ReadAsync<AcademicNodeDetailResponse>(await SendAsync(HttpMethod.Put, path, admin, new UpdateSubjectRequest("ict", ["Science", "BusinessStudies"], regrouped.Node.Version)));
        Assert.Equal(regrouped.Node.Version, same.Node.Version);
        Assert.Single(Audit(created.Node.Id, "academic.node_updated"));

        // Clear the groups (common) and change the code; the audit has the before and after values.
        var cleared = await ReadAsync<AcademicNodeDetailResponse>(await SendAsync(HttpMethod.Put, path, admin, new UpdateSubjectRequest("ICT-2", [], regrouped.Node.Version)));
        Assert.Equal(("ICT-2", 0), (cleared.Node.Code, cleared.Node.Groups.Count));
        using var changes = JsonDocument.Parse(Audit(created.Node.Id, "academic.node_updated").Last()[4]);
        Assert.Equal("ICT", changes.RootElement.GetProperty("subjectCode").GetProperty("from").GetString());
        Assert.Equal(0, changes.RootElement.GetProperty("groups").GetProperty("to").GetArrayLength());

        // Groups below Class 9 and an archived subject are refused.
        var class6 = await CreateAsync(admin, Class6, NewSubject("BAN"));
        await AssertProblemAsync(await SendAsync(HttpMethod.Put, $"/api/v1/academic/subjects/{class6.Node.Id}", admin, new UpdateSubjectRequest("BAN", ["Science"], class6.Node.Version)),
            HttpStatusCode.UnprocessableEntity, "academic.subject.groups_not_allowed");
        var archived = await ReadAsync<AcademicNodeDetailResponse>(await LifecycleAsync(admin, cleared, "archive"));
        await AssertProblemAsync(await SendAsync(HttpMethod.Put, path, admin, new UpdateSubjectRequest("ICT-3", [], archived.Node.Version)), HttpStatusCode.UnprocessableEntity, "academic.node.archived_read_only");
    }

    [Fact]
    public async Task Update_CannotChangeTheClassOrEdition_AndRefusesATakenCode()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var first = await CreateAsync(admin, Class9, NewSubject("PHY"));
        var second = await CreateAsync(admin, Class9, NewSubject("CHE"));
        var path = $"/api/v1/academic/subjects/{second.Node.Id}";

        var body = $$"""{"code":"CHE-1","groups":[],"version":"{{second.Node.Version}}","classId":"{{Class6}}","editionId":"{{Guid.NewGuid()}}"}""";
        var updated = await ReadAsync<AcademicNodeDetailResponse>(await SendRawAsync(HttpMethod.Put, path, admin, body));
        Assert.Equal((Class9, Edition), (updated.Node.ClassId, updated.Node.EditionId));
        Assert.Equal($"{Class9}|{Edition}", _db.Single($"SELECT class_id || '|' || edition_id FROM academic.subjects WHERE id = '{second.Node.Id}'"));

        await AssertProblemAsync(await SendAsync(HttpMethod.Put, path, admin, new UpdateSubjectRequest("phy", [], updated.Node.Version)), HttpStatusCode.Conflict, "academic.subject.code_taken");
        Assert.Equal("PHY", first.Node.Code);
    }

    // ---- Translations -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Translations_AddUpdateRemove_WithVersions_AndAudit()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var created = await CreateAsync(admin, Class6, NewSubject("BAN"));
        var path = $"/api/v1/academic/subjects/{created.Node.Id}/translations";

        var added = await ReadAsync<AcademicNodeDetailResponse>(await SendAsync(HttpMethod.Put, $"{path}/en", admin, new SaveAcademicTranslationRequest("Bangla", null, null)));
        var en = added.Translations.Single(t => t.LanguageCode == "en");

        // Adding again without a version, or replacing with a stale version, is a conflict (never a duplicate or a blind overwrite).
        await AssertProblemAsync(await SendAsync(HttpMethod.Put, $"{path}/en", admin, new SaveAcademicTranslationRequest("Bengali", null, null)), HttpStatusCode.Conflict, "academic.node.version_conflict");
        var replaced = await ReadAsync<AcademicNodeDetailResponse>(await SendAsync(HttpMethod.Put, $"{path}/en", admin, new SaveAcademicTranslationRequest("Bengali", "First language", en.Version)));
        await AssertProblemAsync(await SendAsync(HttpMethod.Put, $"{path}/en", admin, new SaveAcademicTranslationRequest("Old", null, en.Version)), HttpStatusCode.Conflict, "academic.node.version_conflict");
        Assert.Equal("Bengali|First language", _db.Single($"SELECT name || '|' || description FROM academic.subject_translations WHERE subject_id = '{created.Node.Id}' AND language_code = 'en'"));

        // Unknown language, missing or stale version on removal.
        await AssertProblemAsync(await SendAsync(HttpMethod.Put, $"{path}/fr", admin, new SaveAcademicTranslationRequest("Bengali", null, null)), HttpStatusCode.BadRequest, "validation.failed");
        await AssertProblemAsync(await SendAsync(HttpMethod.Delete, $"{path}/en", admin), HttpStatusCode.BadRequest, "validation.failed");
        await AssertProblemAsync(await SendAsync(HttpMethod.Delete, $"{path}/en?version={en.Version}", admin), HttpStatusCode.Conflict, "academic.node.version_conflict");

        var enNow = replaced.Translations.Single(t => t.LanguageCode == "en");
        var removed = await ReadAsync<AcademicNodeDetailResponse>(await SendAsync(HttpMethod.Delete, $"{path}/en?version={enNow.Version}", admin));
        Assert.Equal(["bn"], removed.Node.TranslationLanguages);
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM academic.subject_translations WHERE subject_id = '{created.Node.Id}' AND language_code = 'en'"));
        await AssertProblemAsync(await SendAsync(HttpMethod.Delete, $"{path}/en?version={enNow.Version}", admin), HttpStatusCode.NotFound, "academic.translation.not_found");

        // Re-adding the removed language works (a new row).
        var readded = await ReadAsync<AcademicNodeDetailResponse>(await SendAsync(HttpMethod.Put, $"{path}/en", admin, new SaveAcademicTranslationRequest("Bangla again", null, null)));
        Assert.Equal("Bangla again", readded.Translations.Single(t => t.LanguageCode == "en").Name);

        Assert.Equal(3, Audit(created.Node.Id, "academic.translation_saved").Count);
        Assert.Single(Audit(created.Node.Id, "academic.translation_removed"));
        using var saved = JsonDocument.Parse(Audit(created.Node.Id, "academic.translation_saved")[1][4]);
        Assert.Equal(("Bangla", "Bengali", true), (
            saved.RootElement.GetProperty("name").GetProperty("from").GetString(),
            saved.RootElement.GetProperty("name").GetProperty("to").GetString(),
            saved.RootElement.GetProperty("descriptionChanged").GetBoolean()));
    }

    [Fact]
    public async Task RequiredTranslation_GatesPublishing_AndCannotBeRemovedWhilePublished()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var created = await CreateAsync(admin, Class6, new CreateSubjectRequest(Edition, "ENG", [], [new("en", "English", null)]));

        var refused = await LifecycleRawAsync(admin, created.Node.Id, created.Node.Version, "publish");
        await AssertProblemAsync(refused, HttpStatusCode.UnprocessableEntity, "academic.node.translation_required");
        Assert.Equal(["bn"], created.Node.RequiredMissing);

        var withBangla = await ReadAsync<AcademicNodeDetailResponse>(await SendAsync(HttpMethod.Put, $"/api/v1/academic/subjects/{created.Node.Id}/translations/bn", admin, new SaveAcademicTranslationRequest("ইংরেজি", null, null)));
        var published = await ReadAsync<AcademicNodeDetailResponse>(await LifecycleAsync(admin, withBangla, "publish"));
        var bn = published.Translations.Single(t => t.LanguageCode == "bn");
        var en = published.Translations.Single(t => t.LanguageCode == "en");

        await AssertProblemAsync(await SendAsync(HttpMethod.Delete, $"/api/v1/academic/subjects/{created.Node.Id}/translations/bn?version={bn.Version}", admin),
            HttpStatusCode.UnprocessableEntity, "academic.translation.required_language");
        // English is optional for Bangla Version content: it can be removed while published.
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Delete, $"/api/v1/academic/subjects/{created.Node.Id}/translations/en?version={en.Version}", admin)).StatusCode);
    }

    // ---- Lifecycle and delete -----------------------------------------------------------------------------------

    [Fact]
    public async Task Lifecycle_Transitions_AreEnforced_AndAudited()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var draft = await CreateAsync(admin, Class6, NewSubject("GEO"));

        await AssertProblemAsync(await LifecycleAsync(admin, draft, "unpublish"), HttpStatusCode.UnprocessableEntity, "academic.node.invalid_transition");
        await AssertProblemAsync(await LifecycleAsync(admin, draft, "restore"), HttpStatusCode.UnprocessableEntity, "academic.node.invalid_transition");

        var published = await ReadAsync<AcademicNodeDetailResponse>(await LifecycleAsync(admin, draft, "publish"));
        Assert.Equal(("Published", "Visible"), (published.Node.Status, published.Node.Visibility));
        Assert.NotNull(published.FirstPublishedAt);
        await AssertProblemAsync(await LifecycleAsync(admin, published, "publish"), HttpStatusCode.UnprocessableEntity, "academic.node.invalid_transition");
        await AssertProblemAsync(await LifecycleAsync(admin, draft, "unpublish"), HttpStatusCode.Conflict, "academic.node.version_conflict");

        var unpublished = await ReadAsync<AcademicNodeDetailResponse>(await LifecycleAsync(admin, published, "unpublish"));
        var archived = await ReadAsync<AcademicNodeDetailResponse>(await LifecycleAsync(admin, unpublished, "archive"));
        await AssertProblemAsync(await LifecycleAsync(admin, archived, "publish"), HttpStatusCode.UnprocessableEntity, "academic.node.invalid_transition");
        var restored = await ReadAsync<AcademicNodeDetailResponse>(await LifecycleAsync(admin, archived, "restore"));

        Assert.Equal(("Draft", published.FirstPublishedAt), (restored.Node.Status, restored.FirstPublishedAt));
        var actions = _db.Column($"SELECT action FROM audit.audit_logs WHERE entity_id = '{draft.Node.Id}' AND action LIKE 'academic.node_%' ORDER BY occurred_at, id");
        Assert.Equal(["academic.node_created", "academic.node_published", "academic.node_unpublished", "academic.node_archived", "academic.node_restored"], actions);
        using var status = JsonDocument.Parse(Audit(draft.Node.Id, "academic.node_archived").Single()[4]);
        Assert.Equal(("Draft", "Archived"), (status.RootElement.GetProperty("status").GetProperty("from").GetString(), status.RootElement.GetProperty("status").GetProperty("to").GetString()));
    }

    [Fact]
    public async Task Delete_OnlyANeverPublishedDraftWithoutChapters_AsASoftDelete()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var draft = await CreateAsync(admin, Class6, NewSubject("AGR"));
        var oncePublished = await CreateAsync(admin, Class6, NewSubject("MUS"));
        var withChapter = await CreateAsync(admin, Class6, NewSubject("HIS"));
        var published = await ReadAsync<AcademicNodeDetailResponse>(await LifecycleAsync(admin, oncePublished, "publish"));
        var unpublished = await ReadAsync<AcademicNodeDetailResponse>(await LifecycleAsync(admin, published, "unpublish"));
        _db.Execute($"INSERT INTO academic.chapters (id, subject_id, display_order, created_at) VALUES ('{Guid.NewGuid()}', '{withChapter.Node.Id}', 1, now())");

        await AssertProblemAsync(await SendAsync(HttpMethod.Delete, $"/api/v1/academic/subjects/{draft.Node.Id}?version=1", admin), HttpStatusCode.Conflict, "academic.node.version_conflict");
        await AssertProblemAsync(await SendAsync(HttpMethod.Delete, $"/api/v1/academic/subjects/{unpublished.Node.Id}?version={unpublished.Node.Version}", admin), HttpStatusCode.UnprocessableEntity, "academic.node.previously_published");
        await AssertProblemAsync(await SendAsync(HttpMethod.Delete, $"/api/v1/academic/subjects/{withChapter.Node.Id}?version={withChapter.Node.Version}", admin), HttpStatusCode.UnprocessableEntity, "academic.node.has_children");

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/api/v1/academic/subjects/{draft.Node.Id}?version={draft.Node.Version}", admin)).StatusCode);

        Assert.Equal($"true|{admin.UserId}|1", _db.Single($"SELECT is_deleted::text || '|' || deleted_by || '|' || (SELECT count(*) FROM academic.subject_translations WHERE subject_id = s.id) FROM academic.subjects s WHERE id = '{draft.Node.Id}'"));
        Assert.Single(Audit(draft.Node.Id, "academic.node_deleted"));
        Assert.Equal(2, (await ListAsync(admin, Class6, string.Empty)).TotalCount);

        // Its code is free again (the uniqueness covers non-deleted subjects only).
        await CreateAsync(admin, Class6, NewSubject("AGR"));
    }

    // ---- Reorder ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reorder_RewritesPositions_AndRefusesMismatchesAndStaleVersions()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var a = await CreateAsync(admin, Class9, NewSubject("A"));
        var b = await CreateAsync(admin, Class9, NewSubject("B"));
        var c = await CreateAsync(admin, Class9, NewSubject("C"));
        var archivedC = await ReadAsync<AcademicNodeDetailResponse>(await LifecycleAsync(admin, c, "archive"));
        var path = $"/api/v1/academic/classes/{Class9}/subjects/order";

        await AssertProblemAsync(await SendAsync(HttpMethod.Put, path, admin, Order(a, b)), HttpStatusCode.Conflict, "academic.reorder.siblings_mismatch");
        await AssertProblemAsync(await SendAsync(HttpMethod.Put, path, admin, Order(a, b, c)), HttpStatusCode.Conflict, "academic.node.version_conflict");

        // Archived subjects keep their place and are part of the order.
        var reordered = await ReadAsync<PagedResponse<AcademicNodeSummaryResponse>>(await SendAsync(HttpMethod.Put, path, admin, Order(archivedC, a, b)));
        Assert.Equal(["C", "A", "B"], reordered.Items.Select(item => item.Code));
        Assert.Equal([1, 2, 3], reordered.Items.Select(item => item.DisplayOrder));
        Assert.Equal(["C|1", "A|2", "B|3"], _db.Column($"SELECT code || '|' || display_order FROM academic.subjects WHERE class_id = '{Class9}' ORDER BY display_order"));

        var audit = _db.Rows($"SELECT entity_type, entity_id, metadata::text FROM audit.audit_logs WHERE action = 'academic.children_reordered' AND entity_id = '{Class9}'");
        Assert.Equal(("class", Class9.ToString()), (Assert.Single(audit)[0], audit[0][1]));

        // The same order again: no write, no audit.
        var current = reordered.Items.Select(item => new AcademicReorderItem(item.Id, item.Version)).ToArray();
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, path, admin, new ReorderSubjectsRequest(Edition, current))).StatusCode);
        Assert.Single(_db.Column($"SELECT id FROM audit.audit_logs WHERE action = 'academic.children_reordered' AND entity_id = '{Class9}'"));
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private static CreateSubjectRequest NewSubject(string code) => new(Edition, code, [], [new("bn", $"বিষয় {code}", null)]);

    private static ReorderSubjectsRequest Order(params AcademicNodeDetailResponse[] subjects) =>
        new(Edition, subjects.Select(subject => new AcademicReorderItem(subject.Node.Id, subject.Node.Version)).ToArray());

    /// <summary>No subjects (direct SQL on the disposable database) and no AcademicAdmin mappings.</summary>
    private void Reset() => _db.Execute(
        $"DELETE FROM identity.role_permissions WHERE role_id = '{SystemRoles.AcademicAdminId}'; " +
        "DELETE FROM academic.chapter_translations; DELETE FROM academic.chapters; " +
        "DELETE FROM academic.subject_translations; DELETE FROM academic.subject_groups; DELETE FROM academic.subjects;");

    private void Grant(string code) => _db.Execute(
        $"INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{SystemRoles.AcademicAdminId}', '{Permissions.Catalog.Single(e => e.Code == code).Id}')");

    /// <summary>entity_type, actor, role, outcome, changes, metadata of one action on one entity, oldest first.</summary>
    private List<string[]> Audit(Guid entityId, string action) =>
        _db.Rows($"SELECT entity_type, actor_user_id::text, actor_role, outcome, coalesce(changes::text, '{{}}'), coalesce(metadata::text, '{{}}') FROM audit.audit_logs WHERE entity_id = '{entityId}' AND action = '{action}' ORDER BY occurred_at, id");

    private async Task<AcademicNodeDetailResponse> CreateAsync(TestSessions.SignedIn caller, Guid classId, CreateSubjectRequest request) =>
        await ReadAsync<AcademicNodeDetailResponse>(await CreateRawAsync(caller, classId, request), HttpStatusCode.Created);

    private Task<HttpResponseMessage> CreateRawAsync(TestSessions.SignedIn caller, Guid classId, CreateSubjectRequest request, string language = "en") =>
        SendAsync(HttpMethod.Post, $"/api/v1/academic/classes/{classId}/subjects", caller, request, language);

    private Task<HttpResponseMessage> LifecycleAsync(TestSessions.SignedIn caller, AcademicNodeDetailResponse subject, string operation) =>
        LifecycleRawAsync(caller, subject.Node.Id, subject.Node.Version, operation);

    private Task<HttpResponseMessage> LifecycleRawAsync(TestSessions.SignedIn caller, Guid id, string version, string operation) =>
        SendAsync(HttpMethod.Post, $"/api/v1/academic/subjects/{id}/{operation}", caller, new AcademicVersionRequest(version));

    private async Task<PagedResponse<AcademicNodeSummaryResponse>> ListAsync(TestSessions.SignedIn caller, Guid classId, string query) =>
        await ReadAsync<PagedResponse<AcademicNodeSummaryResponse>>(await SendAsync(HttpMethod.Get, $"/api/v1/academic/classes/{classId}/subjects?{query}", caller));

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, TestSessions.SignedIn? caller, object? body = null, string language = "en") =>
        SendRawAsync(method, path, caller, body is null ? null : JsonSerializer.Serialize(body, Json), language);

    private async Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string path, TestSessions.SignedIn? caller, string? json, string language = "en")
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(method, path);
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        request.Headers.Add("Accept-Language", language);
        if (caller is not null)
        {
            request.Headers.Add("Cookie", caller.Cookie);
        }

        return await client.SendAsync(request);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using (response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(expected == response.StatusCode, $"Expected {expected}, got {response.StatusCode}: {text}");
            return JsonSerializer.Deserialize<T>(text, Json)!;
        }
    }

    private static async Task<string> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        using (response)
        {
            var json = await response.Content.ReadAsStringAsync();
            Assert.True(status == response.StatusCode, $"Expected {status}, got {response.StatusCode}: {json}");
            using var body = JsonDocument.Parse(json);
            Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
            return json;
        }
    }
}

using System.Net;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Domain.Academic;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Content;
using LearningPlatform.IntegrationTests.Infrastructure;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Assessment;

/// <summary>
/// L4 question bank (owner decisions of 2026-12-14) through the real API against a DISPOSABLE database: MCQ questions
/// governed like every content item (author, independent review, publish), their bilingual options and explanations,
/// completeness at submit (application and database), the immutability of a submitted key, a corrected key as a new
/// version, OB-41 duplicate warnings, and that a question is never a Student lesson or a preview on its own.
/// </summary>
public sealed class QuestionBankApiTests(StudentContentApiFactory factory) : IClassFixture<StudentContentApiFactory>
{
    private const string Items = "/api/v1/content/items";
    private const string Questions = "/api/v1/content/questions";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AssessmentTestKit _kit = new(factory);

    private AcademicTestClient Api => _kit.Api;

    [Fact]
    public async Task Question_IsCreatedSavedSubmittedAndPublished_WithItsKeyForAdminsOnly_AndAudited()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        var created = await _kit.CreateQuestionAsync(author, "Class", Class6, "Capital of Bangladesh?", correct: [1], optionCount: 4, withOther: true);
        var draft = AssessmentTestKit.Version(created, 1);
        Assert.Equal(("McqQuestion", "Draft"), (created.Item.ContentType, draft.State));
        Assert.NotNull(draft.Question);
        Assert.Equal(("Medium", 4, 1), (draft.Question!.Difficulty, draft.Question.Options.Count, draft.Question.Options.Count(option => option.IsCorrect)));
        Assert.Equal([1, 2, 3, 4], draft.Question.Options.Select(option => option.Position));
        Assert.All(draft.Question.Options, option => Assert.Equal(2, option.Texts.Count));
        Assert.Equal(["algebra", "chapter one"], draft.Question.Tags);

        // The author edits the whole Draft (two correct options now: a multiple-answer question).
        var saved = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Put, $"{Questions}/{created.Item.Id}/versions/{draft.Id}", author,
            _kit.SaveRequest(draft.Version, "Capital of Bangladesh?", correct: [0, 2], optionCount: 3, difficulty: "Hard")));
        var savedDraft = AssessmentTestKit.Version(saved, 1);
        Assert.Equal(("Hard", 3, 2), (savedDraft.Question!.Difficulty, savedDraft.Question.Options.Count, savedDraft.Question.Options.Count(option => option.IsCorrect)));

        var published = await _kit.PublishAsync(author, reviewer, saved);
        Assert.Equal("Published", AssessmentTestKit.Version(published, 1).State);
        Assert.Equal(savedDraft.Question.Options.Select(option => option.Id), AssessmentTestKit.Version(published, 1).Question!.Options.Select(option => option.Id));

        // The list can be filtered to questions; audit events carry the shape, never a text or the key.
        var list = await ReadAsync<PagedResponse<ContentItemSummaryResponse>>(await Api.SendAsync(HttpMethod.Get, $"{Items}?anchorKind=Class&anchorId={Class6}&contentType=McqQuestion&pageSize=100", author));
        Assert.Contains(list.Items, row => row.Id == created.Item.Id);
        Assert.All(list.Items, row => Assert.Equal("McqQuestion", row.ContentType));
        var audit = string.Join("\n", Api.Db.Column($"SELECT action || ' ' || coalesce(changes::text, '') FROM audit.audit_logs WHERE entity_id IN ('{created.Item.Id}', '{draft.Id}') ORDER BY occurred_at, id"));
        Assert.Contains("content.item_created", audit, StringComparison.Ordinal);
        Assert.Contains("content.draft_updated", audit, StringComparison.Ordinal);
        Assert.Contains("\"correctOptionCount\": 2", audit, StringComparison.Ordinal);
        Assert.DoesNotContain("Capital of Bangladesh", audit, StringComparison.Ordinal);
        Assert.DoesNotContain("Option ", audit, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Question_ShapeIsValidated_AndAnIncompleteQuestionIsNotSubmitted()
    {
        var (author, _) = await _kit.TwoAdminsAsync(Class6);
        foreach (var (name, json) in new[]
        {
            ("one option", _kit.CreateJson("Class", Class6, "Q", optionsJson: _kit.OptionsJson((true, "A")))),
            ("no correct option", _kit.CreateJson("Class", Class6, "Q", optionsJson: _kit.OptionsJson((false, "A"), (false, "B")))),
            ("unknown difficulty", _kit.CreateJson("Class", Class6, "Q", difficulty: "Extreme")),
            ("duplicate tags", _kit.CreateJson("Class", Class6, "Q", tagsJson: "[\"Algebra\",\" algebra \"]")),
            ("a bad tag", _kit.CreateJson("Class", Class6, "Q", tagsJson: "[\"a;b\"]")),
            ("a missing isCorrect", _kit.CreateJson("Class", Class6, "Q", optionsJson: $"[{{\"texts\":[{{\"languageCode\":\"{_kit.DefaultLanguage}\",\"text\":\"A\"}}]}},{{\"isCorrect\":true,\"texts\":[{{\"languageCode\":\"{_kit.DefaultLanguage}\",\"text\":\"B\"}}]}}]")),
            ("an empty option text", _kit.CreateJson("Class", Class6, "Q", optionsJson: _kit.OptionsJson((true, " "), (false, "B")))),
        })
        {
            var refused = await Api.SendRawAsync(HttpMethod.Post, Questions, author, json);
            Assert.True(refused.StatusCode == HttpStatusCode.BadRequest, name);
            refused.Dispose();
        }

        // A Draft may be incomplete (an option only in the other language); submitting it is refused (422), and the
        // database refuses the same submit on its own.
        var json2 = _kit.CreateJson("Class", Class6, "Incomplete", optionsJson:
            $"[{{\"isCorrect\":true,\"texts\":[{{\"languageCode\":\"{_kit.DefaultLanguage}\",\"text\":\"A\"}}]}},{{\"isCorrect\":false,\"texts\":[{{\"languageCode\":\"{_kit.OtherLanguage}\",\"text\":\"B\"}}]}}]");
        var incomplete = await ReadAsync<ContentItemDetailResponse>(await Api.SendRawAsync(HttpMethod.Post, Questions, author, json2), HttpStatusCode.Created);
        var version = AssessmentTestKit.Version(incomplete, 1);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, $"{Items}/{incomplete.Item.Id}/versions/{version.Id}/submit", author,
            new ContentVersionActionRequest(version.Version)), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.QuestionIncomplete);
        var refusedByDatabase = _kit.DbError(
            $"UPDATE content.versions SET state = 'Submitted', submitted_at = now(), required_language_code = '{_kit.DefaultLanguage}' WHERE id = '{version.Id}'");
        Assert.Contains("one correct at least, every option in the required language", refusedByDatabase, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SubmittedKey_IsImmutable_ACorrectionIsANewVersion_WithNewOptionIds()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        var published = await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Class", Class6, "Immutable key", correct: [0]));
        var v1 = AssessmentTestKit.Version(published, 1);

        // The database refuses any change of a non-Draft version's question rows (superuser included).
        Assert.Contains("only while the version is a Draft", _kit.DbError($"UPDATE content.question_options SET is_correct = NOT is_correct WHERE version_id = '{v1.Id}'"), StringComparison.Ordinal);
        Assert.Contains("only while the version is a Draft", _kit.DbError($"DELETE FROM content.question_explanations WHERE version_id = '{v1.Id}'"), StringComparison.Ordinal);
        Assert.Contains("only while the version is a Draft", _kit.DbError($"UPDATE content.question_details SET difficulty = 'Easy' WHERE version_id = '{v1.Id}'"), StringComparison.Ordinal);

        // A correction: a new version copied from v1 (same question, new option ids), the key changed, published.
        var copied = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, $"{Items}/{published.Item.Id}/versions", author,
            new CreateContentVersionRequest(v1.Id, published.Item.Version)), HttpStatusCode.Created);
        var v2 = AssessmentTestKit.Version(copied, 2);
        Assert.Equal(v1.Question!.Options.Select(option => option.IsCorrect), v2.Question!.Options.Select(option => option.IsCorrect));
        Assert.Empty(v1.Question.Options.Select(option => option.Id).Intersect(v2.Question.Options.Select(option => option.Id)));
        var corrected = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Put, $"{Questions}/{published.Item.Id}/versions/{v2.Id}", author,
            _kit.SaveRequest(v2.Version, "Immutable key", correct: [1])));
        var republished = await _kit.ActAsync(reviewer, await _kit.ActAsync(author, corrected, AssessmentTestKit.Version(corrected, 2), "submit"), null, "approve-and-publish", 2);

        var oldVersion = await ReadAsync<ContentVersionResponse>(await Api.SendAsync(HttpMethod.Get, $"{Items}/{published.Item.Id}/versions/{v1.Id}", author));
        Assert.Equal(("Superseded", true), (oldVersion.State, oldVersion.Question!.Options[0].IsCorrect));
        Assert.Equal((false, true), (AssessmentTestKit.Version(republished, 2).Question!.Options[0].IsCorrect, AssessmentTestKit.Version(republished, 2).Question!.Options[1].IsCorrect));
    }

    [Fact]
    public async Task Question_IsNeverAPreview_HasNoFiles_AndTheTwoDraftEndpointsKeepToTheirType()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        var question = await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Class", Class6, "No preview"));
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{Items}/{question.Item.Id}/preview", reviewer,
            new SetContentPreviewRequest(true, question.Item.Version)), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.PreviewNotSupported);

        var draftQuestion = await _kit.CreateQuestionAsync(author, "Class", Class6, "Typed draft");
        var draft = AssessmentTestKit.Version(draftQuestion, 1);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{Items}/{draftQuestion.Item.Id}/versions/{draft.Id}", author,
            new SaveTextNoteDraftRequest(draft.Version, [new(_kit.DefaultLanguage, "Title", "Body")])), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.WrongContentType);
        using (var upload = new MultipartFormDataContent())
        {
            upload.Add(new ByteArrayContent("%PDF-1.4\n%%EOF"u8.ToArray()), "file", "a.pdf");
            using var client = factory.CreateBrowserClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{Items}/{draftQuestion.Item.Id}/versions/{draft.Id}/assets") { Content = upload };
            request.Headers.Add("Cookie", author.Cookie);
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        }

        var note = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, Items, author,
            new CreateTextNoteRequest("Class", Class6, [new(_kit.DefaultLanguage, "A lesson", "Body")])), HttpStatusCode.Created);
        var noteVersion = AssessmentTestKit.Version(note, 1);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{Questions}/{note.Item.Id}/versions/{noteVersion.Id}", author,
            _kit.SaveRequest(noteVersion.Version, "Not a question")), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.WrongContentType);
    }

    [Fact]
    public async Task Question_IsNotAStudentLesson_NotListedAndNotReadable()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        var subject = _kit.PublishedSubject(Class6);
        var question = await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Subject", subject, "SECRET-STEM"));
        var student = await _kit.StudentAsync(Class6);
        factory.Entitlements.Grant(student.UserId, Class6);

        var list = await ReadAsync<PagedResponse<StudentContentItemResponse>>(await Api.SendAsync(HttpMethod.Get, $"/api/v1/me/content?anchorKind=Subject&anchorId={subject}", student));
        Assert.Empty(list.Items);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"/api/v1/me/content/items/{question.Item.Id}", student), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Items}/{question.Item.Id}", student), HttpStatusCode.Forbidden, "auth.forbidden");
    }

    [Fact]
    public async Task Duplicates_AreExactNormalizedStemMatches_InTheClass_AsAWarningOnly()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6, Class9);
        var stem = $"What  is {Guid.NewGuid():N}?";
        var first = await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Class", Class6, stem));
        var second = await _kit.CreateQuestionAsync(author, "Class", Class6, "  " + stem.ToUpperInvariant().Replace("  ", " ", StringComparison.Ordinal) + " ");
        await _kit.CreateQuestionAsync(author, "Class", Class9, stem); // another class: never reported
        await _kit.CreateQuestionAsync(author, "Class", Class6, stem + " (different)");
        var otherAuthor = await _kit.AdminAsync(Class6);
        await _kit.CreateQuestionAsync(otherAuthor, "Class", Class6, stem); // someone else's Draft: not visible

        var duplicates = await ReadAsync<List<QuestionDuplicateResponse>>(await Api.SendAsync(HttpMethod.Get, $"{Questions}/{second.Item.Id}/duplicates", author));
        Assert.Equal([first.Item.Id], duplicates.Select(row => row.ItemId));
        Assert.Equal(_kit.DefaultLanguage, duplicates[0].LanguageCode);
        // Nothing was merged or blocked: both items still exist and the duplicate can be submitted.
        await _kit.ActAsync(author, second, null, "submit");
    }

    [Fact]
    public async Task Question_NeedsContentAuthor_AndTheClassScope()
    {
        var (author, _) = await _kit.TwoAdminsAsync(Class6);
        var outsider = await _kit.AdminAsync(Class9);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, Questions, outsider, _kit.CreateRequest("Class", Class6, "Out of scope")),
            HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
        var question = await _kit.CreateQuestionAsync(author, "Class", Class6, "Scoped");
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Questions}/{question.Item.Id}/duplicates", outsider), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);

        _kit.ResetPermissions();
        _kit.GrantAcademicAdmin(Permissions.ContentReview);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, Questions, author, _kit.CreateRequest("Class", Class6, "No author")), HttpStatusCode.Forbidden, "auth.forbidden");
        var student = await _kit.StudentAsync(Class6);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, Questions, student, _kit.CreateRequest("Class", Class6, "Student")), HttpStatusCode.Forbidden, "auth.forbidden");
    }
}

/// <summary>Shared setup of the L4/L5 tests: sessions, permissions, academic data and the question and quiz calls.</summary>
public sealed class AssessmentTestKit(ContainersApiFactory factory)
{
    public AcademicTestClient Api { get; } = new(factory, factory.PostgresConnectionString);

    /// <summary>Runs a statement as the container's superuser; the database's error message, or an empty string when it succeeded.</summary>
    public string DbError(string sql)
    {
        try
        {
            Api.Db.Execute(sql);
            return string.Empty;
        }
        catch (Npgsql.PostgresException exception)
        {
            return exception.MessageText;
        }
    }

    public string DefaultLanguage => Api.Db.Single("SELECT value #>> '{}' FROM platform.settings WHERE key = 'localization.default_language'");

    public string OtherLanguage => DefaultLanguage == "bn" ? "en" : "bn";

    public async Task<(TestSessions.SignedIn Author, TestSessions.SignedIn Reviewer)> TwoAdminsAsync(params Guid[] classes)
    {
        ResetPermissions();
        GrantAcademicAdmin(Permissions.ContentAuthor, Permissions.ContentReview, Permissions.ContentWithdraw, Permissions.ContentPreview, Permissions.QuizManage);
        return (await AdminAsync(classes), await AdminAsync(classes));
    }

    public async Task<TestSessions.SignedIn> AdminAsync(params Guid[] classes)
    {
        var admin = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        var granter = await TestSessions.CreateAsync(factory);
        TestClassAccess.Assign(Api.Db, admin, granter.UserId, classes);
        return admin;
    }

    public async Task<TestSessions.SignedIn> StudentAsync(params Guid[] classes)
    {
        var approver = await TestSessions.CreateAsync(factory);
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.ConfirmEmail(Api.Db, student.UserId);
        TestClassAccess.Approve(Api.Db, student.UserId, approver.UserId, classes);
        return student;
    }

    public void ResetPermissions() =>
        Api.Db.Execute($"DELETE FROM identity.role_permissions WHERE role_id = '{SystemRoles.AcademicAdminId}'");

    public void GrantAcademicAdmin(params string[] codes)
    {
        foreach (var code in codes)
        {
            Api.Db.Execute(
                "INSERT INTO identity.role_permissions (role_id, permission_id) " +
                $"VALUES ('{SystemRoles.AcademicAdminId}', '{Permissions.Catalog.Single(entry => entry.Code == code).Id}') ON CONFLICT DO NOTHING");
        }
    }

    public Guid PublishedSubject(Guid classId)
    {
        var subject = Api.InsertSubject(classId, $"L4S{Random.Shared.Next(10000, 99999)}");
        Api.Db.Execute($"UPDATE academic.subjects SET status = 'Published', published_at = now(), first_published_at = now() WHERE id = '{subject}'");
        return subject;
    }

    /// <summary>A published chapter under a subject.</summary>
    public Guid PublishedChapter(Guid subject)
    {
        var chapter = Api.InsertChild("chapters", "subject_id", subject);
        Api.Db.Execute($"UPDATE academic.chapters SET status = 'Published', published_at = now(), first_published_at = now() WHERE id = '{chapter}'");
        return chapter;
    }

    public CreateMcqQuestionRequest CreateRequest(
        string kind, Guid anchor, string stem, int[]? correct = null, int optionCount = 3, string difficulty = "Medium", bool withOther = false) =>
        new(kind, anchor, Translations(stem, withOther), difficulty, ["Algebra", "  Chapter   One "], Options(correct ?? [0], optionCount, withOther),
            [new(DefaultLanguage, $"Because {stem}")]);

    public SaveMcqQuestionDraftRequest SaveRequest(string version, string stem, int[]? correct = null, int optionCount = 3, string difficulty = "Medium") =>
        new(version, Translations(stem, false), difficulty, [], Options(correct ?? [0], optionCount, false), [new(DefaultLanguage, $"Because {stem}")]);

    public async Task<ContentItemDetailResponse> CreateQuestionAsync(
        TestSessions.SignedIn author, string kind, Guid anchor, string stem, int[]? correct = null, int optionCount = 3, string difficulty = "Medium", bool withOther = false) =>
        await ReadAsync<ContentItemDetailResponse>(
            await Api.SendAsync(HttpMethod.Post, "/api/v1/content/questions", author, CreateRequest(kind, anchor, stem, correct, optionCount, difficulty, withOther)),
            HttpStatusCode.Created);

    /// <summary>Version 1 submitted by <paramref name="author"/> and published by <paramref name="reviewer"/>.</summary>
    public async Task<ContentItemDetailResponse> PublishAsync(TestSessions.SignedIn author, TestSessions.SignedIn reviewer, ContentItemDetailResponse item) =>
        await ActAsync(reviewer, await ActAsync(author, item, null, "submit"), null, "approve-and-publish");

    public async Task<ContentItemDetailResponse> ActAsync(
        TestSessions.SignedIn caller, ContentItemDetailResponse item, ContentVersionResponse? version, string operation, int number = 1)
    {
        var target = version ?? Version(item, number);
        return await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, $"/api/v1/content/items/{item.Item.Id}/versions/{target.Id}/{operation}", caller,
            new ContentVersionActionRequest(target.Version)));
    }

    public static ContentVersionResponse Version(ContentItemDetailResponse item, int number) => item.Versions.Single(version => version.Number == number);

    public string CreateJson(string kind, Guid anchor, string stem, string? optionsJson = null, string difficulty = "Medium", string tagsJson = "[]") =>
        $$"""
        {"anchorKind":"{{kind}}","anchorId":"{{anchor}}","translations":[{"languageCode":"{{DefaultLanguage}}","title":"{{stem}}","body":"{{stem}}"}],
         "difficulty":"{{difficulty}}","tags":{{tagsJson}},"options":{{optionsJson ?? OptionsJson((true, "A"), (false, "B"))}},"explanations":[]}
        """;

    public string OptionsJson(params (bool Correct, string Text)[] options) =>
        "[" + string.Join(",", options.Select(option =>
            $$"""{"isCorrect":{{(option.Correct ? "true" : "false")}},"texts":[{"languageCode":"{{DefaultLanguage}}","text":"{{option.Text}}"}]}""")) + "]";

    private List<TextNoteTranslationInput> Translations(string stem, bool withOther)
    {
        var label = stem.Trim().Length > 100 ? stem.Trim()[..100] : stem.Trim();
        var translations = new List<TextNoteTranslationInput> { new(DefaultLanguage, label, stem) };
        if (withOther)
        {
            translations.Add(new(OtherLanguage, label, $"[{OtherLanguage}] {stem}"));
        }

        return translations;
    }

    private List<McqOptionInput> Options(int[] correct, int count, bool withOther) =>
        Enumerable.Range(0, count).Select(index =>
        {
            var texts = new List<QuestionTextInput> { new(DefaultLanguage, $"Option {index}") };
            if (withOther)
            {
                texts.Add(new(OtherLanguage, $"[{OtherLanguage}] Option {index}"));
            }

            return new McqOptionInput(correct.Contains(index), texts);
        }).ToList();
}

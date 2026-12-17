using System.Net;
using LearningPlatform.Application.Assessment;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Content;
using LearningPlatform.IntegrationTests.Infrastructure;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Assessment;

/// <summary>
/// L6.2 CQ authoring (owner decision L6-D11, 2026-12-15) through the real API against a DISPOSABLE database: CQ questions
/// governed like every content item (author, independent review, publish), 1–10 sub-questions with marks 1–20, bilingual
/// prompts, model answers and optional marking guides, completeness at submit (application and database), immutability
/// of a submitted CQ, a new version as a copy, the type isolation from MCQ questions and lessons, and that model answers
/// and marking guides never reach Students, previews, quiz pools, timed tests or the audit log.
/// </summary>
public sealed class CqQuestionApiTests(StudentContentApiFactory factory) : IClassFixture<StudentContentApiFactory>
{
    private const string Items = "/api/v1/content/items";
    private const string CqQuestions = "/api/v1/content/cq-questions";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AssessmentTestKit _kit = new(factory);

    private AcademicTestClient Api => _kit.Api;

    [Fact]
    public async Task Cq_IsCreatedSavedSubmittedAndPublished_WithAnswersForAdminsOnly_AndAuditedWithoutTexts()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        var created = await CreateAsync(author, "Class", Class6, Request("Class", Class6, "SECRET-STEM", withOther: true, marks: [3, 4]));
        var draft = AssessmentTestKit.Version(created, 1);
        Assert.Equal(("CqQuestion", "Draft"), (created.Item.ContentType, draft.State));
        Assert.Null(draft.Question);
        var cq = draft.CqQuestion!;
        Assert.Equal(("Medium", 7, 2), (cq.Difficulty, cq.TotalMarks, cq.Parts.Count));
        Assert.Equal(["algebra", "chapter one"], cq.Tags);
        Assert.Equal([(1, 3), (2, 4)], cq.Parts.Select(part => (part.Position, part.Marks)));
        Assert.All(cq.Parts, part => Assert.Equal((2, 2), (part.Prompts.Count, part.ModelAnswers.Count)));
        Assert.Single(cq.Parts[0].MarkingGuides);
        Assert.Empty(cq.Parts[1].MarkingGuides);

        // The author replaces the whole Draft (three parts now).
        var saved = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Put, $"{CqQuestions}/{created.Item.Id}/versions/{draft.Id}", author,
            SaveRequest(draft.Version, "SECRET-STEM", marks: [1, 2, 20], difficulty: "Hard")));
        var savedCq = AssessmentTestKit.Version(saved, 1).CqQuestion!;
        Assert.Equal(("Hard", 23, 3), (savedCq.Difficulty, savedCq.TotalMarks, savedCq.Parts.Count));

        var published = await _kit.PublishAsync(author, reviewer, saved);
        var publishedVersion = AssessmentTestKit.Version(published, 1);
        Assert.Equal("Published", publishedVersion.State);
        Assert.Equal(savedCq.Parts.Select(part => part.Id), publishedVersion.CqQuestion!.Parts.Select(part => part.Id));
        var single = await ReadAsync<ContentVersionResponse>(await Api.SendAsync(HttpMethod.Get, $"{Items}/{published.Item.Id}/versions/{publishedVersion.Id}", reviewer));
        Assert.Equal((23, (McqQuestionResponse?)null), (single.CqQuestion!.TotalMarks, single.Question));

        // The list can be filtered to CQs; MCQ questions keep their own type and never carry a CQ.
        var mcq = await _kit.CreateQuestionAsync(author, "Class", Class6, "An MCQ beside the CQ");
        Assert.Null(AssessmentTestKit.Version(mcq, 1).CqQuestion);
        var list = await ReadAsync<PagedResponse<ContentItemSummaryResponse>>(await Api.SendAsync(HttpMethod.Get,
            $"{Items}?anchorKind=Class&anchorId={Class6}&contentType=CqQuestion&pageSize=100", author));
        Assert.Contains(list.Items, row => row.Id == created.Item.Id);
        Assert.All(list.Items, row => Assert.Equal("CqQuestion", row.ContentType));

        // Audit events carry the shape, never a stem, prompt, model answer or marking guide.
        var audit = string.Join("\n", Api.Db.Column(
            $"SELECT action || ' ' || coalesce(changes::text, '') || ' ' || coalesce(metadata::text, '') FROM audit.audit_logs WHERE entity_id IN ('{created.Item.Id}', '{draft.Id}') ORDER BY occurred_at, id"));
        Assert.Contains("content.item_created", audit, StringComparison.Ordinal);
        Assert.Contains("content.draft_updated", audit, StringComparison.Ordinal);
        Assert.Contains("\"totalMarks\": 23", audit, StringComparison.Ordinal);
        Assert.Contains("\"partCount\": 3", audit, StringComparison.Ordinal);
        foreach (var secret in new[] { "SECRET-STEM", "SECRET-PROMPT", "SECRET-ANSWER", "SECRET-GUIDE" })
        {
            Assert.DoesNotContain(secret, audit, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Cq_ShapeIsValidated_AndAnIncompleteCqIsNotSubmitted()
    {
        var (author, _) = await _kit.TwoAdminsAsync(Class6);
        var lang = _kit.DefaultLanguage;
        string Part(string marks = "2", string? prompts = null, string? answers = null, string? guides = null, string extra = "") =>
            $$"""{"marks":{{marks}},"prompts":{{prompts ?? $"[{{\"languageCode\":\"{lang}\",\"text\":\"P\"}}]"}},"modelAnswers":{{answers ?? "[]"}},"markingGuides":{{guides ?? "[]"}}{{extra}}}""";
        string Json(string parts, string extra = "") =>
            $$"""
            {"anchorKind":"Class","anchorId":"{{Class6}}","translations":[{"languageCode":"{{lang}}","title":"CQ","body":"Stem"}],
             "difficulty":"Medium","tags":[],"parts":{{parts}}{{extra}}}
            """;
        string Texts(string text) => $$"""[{"languageCode":"{{lang}}","text":"{{text}}"}]""";

        foreach (var (name, json) in new[]
        {
            ("no parts", Json("[]")),
            ("eleven parts", Json("[" + string.Join(",", Enumerable.Repeat(Part(), 11)) + "]")),
            ("zero marks", Json($"[{Part(marks: "0")}]")),
            ("21 marks", Json($"[{Part(marks: "21")}]")),
            ("fractional marks", Json($"[{Part(marks: "1.5")}]")),
            ("missing marks", Json($$"""[{"prompts":{{Texts("P")}},"modelAnswers":[],"markingGuides":[]}]""")),
            ("no prompt", Json($"[{Part(prompts: "[]")}]")),
            ("a blank prompt", Json($"[{Part(prompts: Texts(" "))}]")),
            ("a prompt over 2000", Json($"[{Part(prompts: Texts(new string('p', 2001)))}]")),
            ("a model answer over 10000", Json($"[{Part(answers: Texts(new string('a', 10001)))}]")),
            ("a marking guide over 5000", Json($"[{Part(guides: Texts(new string('g', 5001)))}]")),
            ("a repeated prompt language", Json($$"""[{{Part(prompts: $$"""[{"languageCode":"{{lang}}","text":"A"},{"languageCode":"{{lang}}","text":"B"}]""")}}]""")),
            ("an unknown language", Json($$"""[{{Part(answers: """[{"languageCode":"xx","text":"A"}]""")}}]""")),
            ("an unknown part field", Json($"[{Part(extra: ",\"isCorrect\":true")}]")),
            ("an unknown request field", Json($"[{Part()}]", ",\"options\":[]")),
            ("an unknown difficulty", Json($"[{Part()}]").Replace("\"Medium\"", "\"Extreme\"", StringComparison.Ordinal)),
        })
        {
            var refused = await Api.SendRawAsync(HttpMethod.Post, CqQuestions, author, json);
            Assert.True(refused.StatusCode == HttpStatusCode.BadRequest, name);
            refused.Dispose();
        }

        // The limits themselves are accepted.
        var limits = Json("[" + string.Join(",", Enumerable.Range(0, 10).Select(index => Part(
            marks: index == 0 ? "1" : "20", prompts: Texts(new string('p', 2000)), answers: Texts(new string('a', 10000)), guides: Texts(new string('g', 5000))))) + "]");
        var atLimits = await ReadAsync<ContentItemDetailResponse>(await Api.SendRawAsync(HttpMethod.Post, CqQuestions, author, limits), HttpStatusCode.Created);
        Assert.Equal((10, 181), (AssessmentTestKit.Version(atLimits, 1).CqQuestion!.Parts.Count, AssessmentTestKit.Version(atLimits, 1).CqQuestion!.TotalMarks));

        // A Draft may be incomplete (no model answer, or a prompt only in the other language); submitting it is refused
        // (422), and the database refuses the same submit on its own.
        foreach (var incompleteJson in new[]
        {
            Json($"[{Part(answers: "[]", guides: Texts("Only a guide"))}]"),
            Json($$"""[{{Part(prompts: $$"""[{"languageCode":"{{_kit.OtherLanguage}}","text":"P"}]""", answers: Texts("A"))}}]"""),
        })
        {
            var incomplete = await ReadAsync<ContentItemDetailResponse>(await Api.SendRawAsync(HttpMethod.Post, CqQuestions, author, incompleteJson), HttpStatusCode.Created);
            var version = AssessmentTestKit.Version(incomplete, 1);
            await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, $"{Items}/{incomplete.Item.Id}/versions/{version.Id}/submit", author,
                new ContentVersionActionRequest(version.Version)), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.CqQuestionIncomplete);
            Assert.Contains("a CQ is submitted with 1-10 parts", _kit.DbError(
                $"UPDATE content.versions SET state = 'Submitted', submitted_at = now(), required_language_code = '{_kit.DefaultLanguage}' WHERE id = '{version.Id}'"),
                StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task SubmittedCq_IsImmutable_TheDatabaseKeepsTheTypes_AndANewVersionIsACopyWithNewPartIds()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        var published = await _kit.PublishAsync(author, reviewer, await CreateAsync(author, "Class", Class6, Request("Class", Class6, "Immutable CQ", marks: [2, 3])));
        var v1 = AssessmentTestKit.Version(published, 1);

        // The database refuses any change of a non-Draft version's CQ rows (superuser included).
        Assert.Contains("only while the version is a Draft", _kit.DbError($"UPDATE content.cq_parts SET marks = 5 WHERE version_id = '{v1.Id}'"), StringComparison.Ordinal);
        Assert.Contains("only while the version is a Draft", _kit.DbError($"UPDATE content.cq_part_answers SET model_answer = 'x' WHERE version_id = '{v1.Id}'"), StringComparison.Ordinal);
        Assert.Contains("only while the version is a Draft", _kit.DbError($"DELETE FROM content.cq_part_prompts WHERE version_id = '{v1.Id}'"), StringComparison.Ordinal);
        Assert.Contains("only while the version is a Draft", _kit.DbError($"UPDATE content.question_details SET difficulty = 'Easy' WHERE version_id = '{v1.Id}'"), StringComparison.Ordinal);
        Assert.Contains("is not allowed", _kit.DbError("TRUNCATE content.cq_part_answers"), StringComparison.Ordinal);

        // CQ rows belong to CQ items only, MCQ rows to MCQ items only; a text never points at another version's part.
        var mcqDraft = AssessmentTestKit.Version(await _kit.CreateQuestionAsync(author, "Class", Class6, "MCQ draft"), 1);
        Assert.Contains("CQ rows belong to CqQuestion items only", _kit.DbError(
            $"INSERT INTO content.cq_parts (id, version_id, position, marks) VALUES ('{Guid.NewGuid()}', '{mcqDraft.Id}', 1, 1)"), StringComparison.Ordinal);
        var cqDraft = AssessmentTestKit.Version(await CreateAsync(author, "Class", Class6, Request("Class", Class6, "CQ draft")), 1);
        Assert.Contains("question rows belong to McqQuestion items only", _kit.DbError(
            $"INSERT INTO content.question_options (id, version_id, position, is_correct) VALUES ('{Guid.NewGuid()}', '{cqDraft.Id}', 1, true)"), StringComparison.Ordinal);
        Assert.Contains("fk_cq_part_prompts_parts", _kit.DbError(
            $"INSERT INTO content.cq_part_prompts (part_id, version_id, language_code, text) VALUES ('{v1.CqQuestion!.Parts[0].Id}', '{cqDraft.Id}', '{_kit.OtherLanguage}', 'x')"),
            StringComparison.Ordinal);

        // A new version copied from v1: the same CQ with new part ids; changed and republished, v1 keeps its marks.
        var copied = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, $"{Items}/{published.Item.Id}/versions", author,
            new CreateContentVersionRequest(v1.Id, published.Item.Version)), HttpStatusCode.Created);
        var v2 = AssessmentTestKit.Version(copied, 2);
        Assert.Equal(v1.CqQuestion.Parts.Select(part => (part.Marks, part.ModelAnswers[0].Text)), v2.CqQuestion!.Parts.Select(part => (part.Marks, part.ModelAnswers[0].Text)));
        Assert.Empty(v1.CqQuestion.Parts.Select(part => part.Id).Intersect(v2.CqQuestion.Parts.Select(part => part.Id)));
        var changed = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Put, $"{CqQuestions}/{published.Item.Id}/versions/{v2.Id}", author,
            SaveRequest(v2.Version, "Immutable CQ", marks: [10])));
        var republished = await _kit.ActAsync(reviewer, await _kit.ActAsync(author, changed, AssessmentTestKit.Version(changed, 2), "submit"), null, "approve-and-publish", 2);
        Assert.Equal(10, AssessmentTestKit.Version(republished, 2).CqQuestion!.TotalMarks);
        var oldVersion = await ReadAsync<ContentVersionResponse>(await Api.SendAsync(HttpMethod.Get, $"{Items}/{published.Item.Id}/versions/{v1.Id}", author));
        Assert.Equal(("Superseded", 5), (oldVersion.State, oldVersion.CqQuestion!.TotalMarks));
    }

    [Fact]
    public async Task Cq_IsNeverAPreview_HasNoFiles_NoDuplicateWarnings_AndEachDraftEndpointKeepsToItsType()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        var cq = await _kit.PublishAsync(author, reviewer, await CreateAsync(author, "Class", Class6, Request("Class", Class6, "No preview")));
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{Items}/{cq.Item.Id}/preview", reviewer,
            new SetContentPreviewRequest(true, cq.Item.Version)), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.PreviewNotSupported);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"/api/v1/content/questions/{cq.Item.Id}/duplicates", author),
            HttpStatusCode.UnprocessableEntity, ContentErrorCodes.WrongContentType);

        var draftCq = await CreateAsync(author, "Class", Class6, Request("Class", Class6, "Typed draft"));
        var draft = AssessmentTestKit.Version(draftCq, 1);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{Items}/{draftCq.Item.Id}/versions/{draft.Id}", author,
            new SaveTextNoteDraftRequest(draft.Version, [new(_kit.DefaultLanguage, "Title", "Body")])), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.WrongContentType);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"/api/v1/content/questions/{draftCq.Item.Id}/versions/{draft.Id}", author,
            _kit.SaveRequest(draft.Version, "Not an MCQ")), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.WrongContentType);
        using (var upload = new MultipartFormDataContent())
        {
            upload.Add(new ByteArrayContent("%PDF-1.4\n%%EOF"u8.ToArray()), "file", "a.pdf");
            using var client = factory.CreateBrowserClient();
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{Items}/{draftCq.Item.Id}/versions/{draft.Id}/assets") { Content = upload };
            request.Headers.Add("Cookie", author.Cookie);
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        }

        // The CQ endpoint refuses an MCQ question and a lesson.
        var mcq = await _kit.CreateQuestionAsync(author, "Class", Class6, "An MCQ");
        var mcqVersion = AssessmentTestKit.Version(mcq, 1);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{CqQuestions}/{mcq.Item.Id}/versions/{mcqVersion.Id}", author,
            SaveRequest(mcqVersion.Version, "Not a CQ")), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.WrongContentType);
        var note = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, Items, author,
            new CreateTextNoteRequest("Class", Class6, [new(_kit.DefaultLanguage, "A lesson", "Body")])), HttpStatusCode.Created);
        var noteVersion = AssessmentTestKit.Version(note, 1);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{CqQuestions}/{note.Item.Id}/versions/{noteVersion.Id}", author,
            SaveRequest(noteVersion.Version, "Not a CQ")), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.WrongContentType);
    }

    [Fact]
    public async Task PublishedCq_NeverReachesStudentsDirectly_OrQuizPools_AndIsATestQuestionWithoutReservation()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        _kit.GrantAcademicAdmin(Permissions.ExamManage);
        var subject = _kit.PublishedSubject(Class6);
        var cq = await _kit.PublishAsync(author, reviewer, await CreateAsync(author, "Subject", subject, Request("Subject", subject, "SECRET-STEM")));
        var student = await _kit.StudentAsync(Class6);
        factory.Entitlements.Grant(student.UserId, Class6);

        // Not a lesson: never listed, never readable, and the admin API refuses Students.
        var list = await Api.SendAsync(HttpMethod.Get, $"/api/v1/me/content?anchorKind=Subject&anchorId={subject}", student);
        var listBody = await list.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Empty(Json<PagedResponse<StudentContentItemResponse>>(listBody).Items);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"/api/v1/me/content/items/{cq.Item.Id}", student), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Items}/{cq.Item.Id}", student), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, CqQuestions, student, Request("Class", Class6, "Student")), HttpStatusCode.Forbidden, "auth.forbidden");

        // Not in a practice quiz pool: a quiz whose anchor holds only the CQ has no questions to publish with.
        var quiz = await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Post, "/api/v1/quizzes", author,
            new CreateQuizRequest("Subject", subject, [new(_kit.DefaultLanguage, "Practice", null)], [new(null, 1)])), HttpStatusCode.Created);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, $"/api/v1/quizzes/{quiz.Id}/publish", reviewer, new QuizActionRequest(quiz.Version)),
            HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.QuizNotEnoughQuestions);

        // L6.3 (L6-D16): a timed-test question, never reserved (CQs are never in practice quizzes).
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"/api/v1/tests/question-reservations/{cq.Item.Id}", author, new SetQuestionReservationRequest(true)),
            HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.ReservationNotAQuestion);
        var test = await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Post, "/api/v1/tests", author, new CreateTestRequest(
                "Subject", subject, [new(_kit.DefaultLanguage, "Exam", null)], 10, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddHours(1), 1, [cq.Item.Id])),
            HttpStatusCode.Created);
        Assert.Equal(("CqQuestion", true), (test.Questions[0].ContentType, test.HasCqQuestions));
        Assert.Contains("only McqQuestion items are reserved", _kit.DbError(
            $"INSERT INTO assessment.reserved_questions (item_id, is_reserved, changed_by, changed_at) VALUES ('{cq.Item.Id}', true, '{author.UserId}', now())"),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cq_NeedsContentAuthor_TheClassScope_AndTheAuthorsOwnDraft()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        var outsider = await _kit.AdminAsync(Class9);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, CqQuestions, outsider, Request("Class", Class6, "Out of scope")),
            HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
        var cq = await CreateAsync(author, "Class", Class6, Request("Class", Class6, "Scoped"));
        var draft = AssessmentTestKit.Version(cq, 1);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{CqQuestions}/{cq.Item.Id}/versions/{draft.Id}", outsider, SaveRequest(draft.Version, "x")),
            HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Items}/{cq.Item.Id}", outsider), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);

        // Another admin of the class never sees nor saves the author's Draft; a stale token is a conflict.
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{CqQuestions}/{cq.Item.Id}/versions/{draft.Id}", reviewer, SaveRequest(draft.Version, "x")),
            HttpStatusCode.NotFound, ContentErrorCodes.VersionNotFound);
        var saved = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Put, $"{CqQuestions}/{cq.Item.Id}/versions/{draft.Id}", author, SaveRequest(draft.Version, "v2")));
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{CqQuestions}/{cq.Item.Id}/versions/{draft.Id}", author, SaveRequest(draft.Version, "stale")),
            HttpStatusCode.Conflict, ContentErrorCodes.VersionConflict);

        // The author never reviews their own CQ; a submitted CQ is no longer editable.
        var submitted = await _kit.ActAsync(author, saved, null, "submit");
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, $"{Items}/{cq.Item.Id}/versions/{draft.Id}/approve-and-publish", author,
            new ContentVersionActionRequest(AssessmentTestKit.Version(submitted, 1).Version)), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.SelfReviewForbidden);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{CqQuestions}/{cq.Item.Id}/versions/{draft.Id}", author,
            SaveRequest(AssessmentTestKit.Version(submitted, 1).Version, "late")), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.VersionNotEditable);

        // Without content.author: 403; anonymous: 401.
        _kit.ResetPermissions();
        _kit.GrantAcademicAdmin(Permissions.ContentReview);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, CqQuestions, author, Request("Class", Class6, "No author")), HttpStatusCode.Forbidden, "auth.forbidden");
        using var anonymous = await Api.SendAsync(HttpMethod.Post, CqQuestions, null, Request("Class", Class6, "Anonymous"));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    private async Task<ContentItemDetailResponse> CreateAsync(TestSessions.SignedIn author, string kind, Guid anchor, CreateCqQuestionRequest request)
    {
        Assert.Equal((kind, anchor), (request.AnchorKind, request.AnchorId));
        return await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, CqQuestions, author, request), HttpStatusCode.Created);
    }

    /// <summary>A CQ with one part per mark; each part has a prompt and a model answer (and, for the first, a marking guide).</summary>
    private CreateCqQuestionRequest Request(string kind, Guid anchor, string stem, bool withOther = false, int[]? marks = null) =>
        new(kind, anchor, Translations(stem, withOther), "Medium", ["Algebra", "  Chapter   One "], Parts(marks ?? [2], withOther));

    private SaveCqQuestionDraftRequest SaveRequest(string version, string stem, int[]? marks = null, string difficulty = "Medium") =>
        new(version, Translations(stem, false), difficulty, [], Parts(marks ?? [2], false));

    private List<TextNoteTranslationInput> Translations(string stem, bool withOther)
    {
        var translations = new List<TextNoteTranslationInput> { new(_kit.DefaultLanguage, stem, stem) };
        if (withOther)
        {
            translations.Add(new(_kit.OtherLanguage, stem, $"[{_kit.OtherLanguage}] {stem}"));
        }

        return translations;
    }

    private List<CqPartInput> Parts(int[] marks, bool withOther) =>
        marks.Select((mark, index) => new CqPartInput(
            mark,
            Texts($"SECRET-PROMPT {index}", withOther),
            Texts($"SECRET-ANSWER {index}", withOther),
            index == 0 ? [new(_kit.DefaultLanguage, $"SECRET-GUIDE {index}")] : [])).ToList();

    private List<QuestionTextInput> Texts(string text, bool withOther)
    {
        var texts = new List<QuestionTextInput> { new(_kit.DefaultLanguage, text) };
        if (withOther)
        {
            texts.Add(new(_kit.OtherLanguage, $"[{_kit.OtherLanguage}] {text}"));
        }

        return texts;
    }

    private static T Json<T>(string body) =>
        System.Text.Json.JsonSerializer.Deserialize<T>(body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
}

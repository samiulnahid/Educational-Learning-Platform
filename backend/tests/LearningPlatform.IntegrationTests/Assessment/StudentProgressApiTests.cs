using System.Net;
using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Assessment;

/// <summary>
/// L7a "My results and progress" (owner decisions D1–D6, 2026-12-20) through the real API against a DISPOSABLE database:
/// the latest submitted or finished attempt counts (D2), totals roll up subtopic → topic → chapter → subject → class,
/// test numbers stay hidden until released (an MCQ-only test at its close; a test with CQs only by the explicit release)
/// and MCQ counts and CQ marks are reported apart (D3), raw counts only (D4), no entitlement needed (D5); the Student is
/// the session's user and only current approved classes are read; no question text, options or keys; never cached.
/// </summary>
public sealed class StudentProgressApiTests(TimedTestApiFactory factory) : IClassFixture<TimedTestApiFactory>, IDisposable
{
    private const string Quizzes = "/api/v1/quizzes";
    private const string Tests = "/api/v1/tests";
    private const string Mine = "/api/v1/me";
    // Each fact has its own class (the facts share one disposable database, and class totals count every item of the class).
    private static readonly Guid Class7 = AcademicReferenceData.ClassId(7);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);
    private static readonly Guid Class10 = AcademicReferenceData.ClassId(10);
    private static readonly Guid Class11 = AcademicReferenceData.ClassId(11);
    private static readonly Guid Class12 = AcademicReferenceData.ClassId(12);

    private readonly AssessmentTestKit _kit = new(factory);

    private AcademicTestClient Api => _kit.Api;

    private DateTimeOffset Now => factory.Clock.GetUtcNow();

    public void Dispose() => factory.Clock.Reset();

    [Fact]
    public async Task Progress_CountsTheLatestResults_RollsUpTheTree_HidesTestScoresUntilTheClose_AndKeepsHistory()
    {
        var setup = await SetupAsync(Class10);
        var chapterQuestions = new[]
        {
            await PublishedQuestionAsync(setup, "Chapter", setup.Chapter),
            await PublishedQuestionAsync(setup, "Chapter", setup.Chapter),
        };
        var subtopicQuestion = await PublishedQuestionAsync(setup, "Subtopic", setup.Subtopic);
        var quizA = await PublishedQuizAsync(setup, "Chapter", setup.Chapter, 2);
        var quizB = await PublishedQuizAsync(setup, "Subtopic", setup.Subtopic, 1);
        var testQuestions = new[]
        {
            await PublishedQuestionAsync(setup, "Chapter", setup.Chapter, reserve: true),
            await PublishedQuestionAsync(setup, "Chapter", setup.Chapter, reserve: true),
        };
        var test = await PublishedTestAsync(setup, "Chapter", setup.Chapter, testQuestions);
        // A test whose window has not opened is not counted yet.
        await PublishedTestAsync(setup, "Chapter", setup.Chapter,
            [await PublishedQuestionAsync(setup, "Chapter", setup.Chapter, reserve: true)], opens: Now.AddDays(1), closes: Now.AddDays(2));
        var student = await StudentAsync(Class10);
        var keys = Keys([.. chapterQuestions, subtopicQuestion, .. testQuestions]);

        var before = await SummaryAsync(student);
        Assert.Equal(10, Assert.Single(before.Classes).Grade);
        Assert.Equal(new StudentPracticeProgress(2, 0, 0, 0), before.Classes[0].Totals.Practice);
        Assert.Equal(new StudentTestProgress(1, 0, 0, 0, 0, 0, 0), before.Classes[0].Totals.Tests);

        // Quiz A: all right, then all wrong. The latest counts (D2), not the best.
        await SubmitQuizAsync(student, quizA.Id, attempt => attempt.Questions.Select(question =>
            new QuizAnswerInput(question.Position, [question.Options.First(option => keys.Contains(option.Id)).Id])).ToList());
        await SubmitQuizAsync(student, quizA.Id, attempt => attempt.Questions.Select(question =>
            new QuizAnswerInput(question.Position, [question.Options.First(option => !keys.Contains(option.Id)).Id])).ToList());
        // Quiz B: started, never submitted (not a result).
        await ReadAsync<StudentQuizAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/quizzes/{quizB.Id}/attempts", student));
        // The test: one of two right, submitted while the window is open.
        var testAttempt = await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/tests/{test.Id}/attempts", student));
        var first = testAttempt.Questions[0];
        await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Put, $"{Mine}/test-attempts/{testAttempt.Id}/answers/{first.Position}", student,
            new SaveTestAnswerRequest(first.Options.Where(option => keys.Contains(option.Id)).Select(option => option.Id).ToList())));
        await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/test-attempts/{testAttempt.Id}/submit", student));

        var during = await SummaryAsync(student);
        Assert.Equal(new StudentPracticeProgress(2, 1, 0, 2), during.Classes[0].Totals.Practice);
        Assert.Equal(new StudentTestProgress(1, 1, 1, 0, 0, 0, 0), during.Classes[0].Totals.Tests);

        // The tree: the subtopic's quiz counts for its topic and up; the chapter's items for the chapter and up.
        using var classResponse = await Api.SendAsync(HttpMethod.Get, $"{Mine}/progress/classes/{Class10}", student);
        var classBody = await classResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, classResponse.StatusCode);
        Assert.Equal("no-store", classResponse.Headers.CacheControl?.ToString());
        AssertNoQuestionContent(classBody);
        var tree = Json<StudentClassProgressResponse>(classBody);
        var subject = Assert.Single(tree.Subjects);
        var chapter = Assert.Single(subject.Chapters);
        var topic = Assert.Single(chapter.Topics);
        Assert.Equal((setup.Subject, setup.Chapter, setup.Topic), (subject.Id, chapter.Id, topic.Id));
        Assert.Equal(during.Classes[0].Totals, tree.Totals);
        Assert.Equal(tree.Totals, subject.Totals);
        Assert.Equal(tree.Totals, chapter.Totals);
        Assert.Equal(new StudentProgressTotals(new(1, 0, 0, 0), new(0, 0, 0, 0, 0, 0, 0)), topic.Totals);
        Assert.False(string.IsNullOrEmpty(subject.Text.Name));

        // History: newest first; scores only where available; never the unreleased test's score.
        using var historyResponse = await Api.SendAsync(HttpMethod.Get, $"{Mine}/attempts", student);
        var historyBody = await historyResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        Assert.Equal("no-store", historyResponse.Headers.CacheControl?.ToString());
        AssertNoQuestionContent(historyBody);
        var history = Json<PagedResponse<StudentAttemptHistoryItemResponse>>(historyBody);
        Assert.Equal(4, history.TotalCount);
        Assert.Equal(["Test", "Quiz", "Quiz", "Quiz"], history.Items.Select(item => item.Kind));
        var testItem = history.Items[0];
        Assert.Equal((testAttempt.Id, "Submitted", (int?)1, false), (testItem.AttemptId, testItem.Status, testItem.AttemptNumber, testItem.ResultsAvailable));
        Assert.Equal(((int?)null, (int?)null, (int?)null, (int?)null), (testItem.CorrectCount, testItem.McqQuestionCount, testItem.CqMarks, testItem.CqMaxMarks));
        Assert.Equal(("InProgress", false, (int?)null), (history.Items[1].Status, history.Items[1].ResultsAvailable, history.Items[1].CorrectCount));
        Assert.Equal((quizA.Id, true, (int?)0, (int?)2), (history.Items[2].ActivityId, history.Items[2].ResultsAvailable, history.Items[2].CorrectCount, history.Items[2].McqQuestionCount));
        Assert.Equal((true, (int?)2, (int?)2), (history.Items[3].ResultsAvailable, history.Items[3].CorrectCount, history.Items[3].McqQuestionCount));
        Assert.All(history.Items, item => Assert.Equal(((int?)null, (int?)null), (item.CqMarks, item.CqMaxMarks)));

        // Filters and paging.
        Assert.Equal(3, (await HistoryAsync(student, "?kind=Quiz")).TotalCount);
        Assert.Equal(testAttempt.Id, Assert.Single((await HistoryAsync(student, "?kind=Test")).Items).AttemptId);
        var page2 = await HistoryAsync(student, "?page=2&pageSize=3");
        Assert.Equal((4, 2, 3), (page2.TotalCount, page2.Page, page2.PageSize));
        Assert.Equal(history.Items[3].AttemptId, Assert.Single(page2.Items).AttemptId);

        // The window closes: the MCQ-only test is released, its MCQ score counts and appears in the history.
        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(new StudentTestProgress(1, 1, 0, 1, 2, 0, 0), (await SummaryAsync(student)).Classes[0].Totals.Tests);
        var released = (await HistoryAsync(student, "?kind=Test")).Items.Single();
        Assert.Equal((true, (int?)1, (int?)2, (int?)null), (released.ResultsAvailable, released.CorrectCount, released.McqQuestionCount, released.CqMarks));

        // An archived quiz and a hidden topic leave the coverage; their attempts stay in the history.
        await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Post, $"{Quizzes}/{quizA.Id}/archive", setup.Reviewer,
            new QuizActionRequest((await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Get, $"{Quizzes}/{quizA.Id}", setup.Reviewer))).Version)));
        Api.Db.Execute($"UPDATE academic.topics SET status = 'Draft', published_at = NULL WHERE id = '{setup.Topic}'");
        var after = await SummaryAsync(student);
        Assert.Equal(new StudentPracticeProgress(0, 0, 0, 0), after.Classes[0].Totals.Practice);
        Assert.Equal(1, after.Classes[0].Totals.Tests.Available);
        Assert.Empty(Assert.Single(Assert.Single((await ClassAsync(student, Class10)).Subjects).Chapters).Topics);
        Assert.Equal(4, (await HistoryAsync(student, string.Empty)).TotalCount);
    }

    [Fact]
    public async Task CqTest_MarksStayHiddenUntilTheExplicitRelease_AndAreReportedApartFromTheMcqScore()
    {
        var setup = await SetupAsync(Class11);
        var grader = await _kit.AdminAsync(Class11);
        var mcq = await PublishedQuestionAsync(setup, "Subject", setup.Subject, reserve: true);
        var key = AssessmentTestKit.Version(mcq, 1).Question!.Options.Single(option => option.IsCorrect).Id;
        var cq = await _kit.PublishAsync(setup.Author, setup.Reviewer, await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, "/api/v1/content/cq-questions",
            setup.Author, new CreateCqQuestionRequest("Subject", setup.Subject, [new(_kit.DefaultLanguage, "Progress CQ", "STEM-TEXT read")], "Medium", [],
                [Part(3, 0), Part(2, 1)])), HttpStatusCode.Created));
        var test = await PublishedTestAsync(setup, "Subject", setup.Subject, [mcq, cq]);
        var student = await StudentAsync(Class11);

        var attempt = await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/tests/{test.Id}/attempts", student));
        var mcqQuestion = attempt.Questions.Single(question => question.ContentType == "McqQuestion");
        var cqQuestion = attempt.Questions.Single(question => question.ContentType == "CqQuestion");
        await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Put, $"{Mine}/test-attempts/{attempt.Id}/answers/{mcqQuestion.Position}", student,
            new SaveTestAnswerRequest([key])));
        foreach (var part in cqQuestion.CqParts!)
        {
            await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Put,
                $"{Mine}/test-attempts/{attempt.Id}/cq-answers/{cqQuestion.Position}/parts/{part.PartId}", student, new SaveTestCqAnswerRequest("MY-ANSWER")));
        }

        await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/test-attempts/{attempt.Id}/submit", student));

        // Closed and fully graded, but not released: nothing is shown.
        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        await ReadAsync<GradingAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"/api/v1/grading/attempts/{attempt.Id}/claim", grader));
        await ReadAsync<GradingAttemptResponse>(await Api.SendAsync(HttpMethod.Put, $"/api/v1/grading/attempts/{attempt.Id}/parts/{cqQuestion.CqParts![0].PartId}", grader,
            new GradeCqPartRequest(2, "GRADER-COMMENT")));
        await ReadAsync<GradingAttemptResponse>(await Api.SendAsync(HttpMethod.Put, $"/api/v1/grading/attempts/{attempt.Id}/parts/{cqQuestion.CqParts[1].PartId}", grader,
            new GradeCqPartRequest(1, null)));
        Assert.Equal(new StudentTestProgress(1, 1, 1, 0, 0, 0, 0), (await SummaryAsync(student)).Classes[0].Totals.Tests);
        var hidden = Assert.Single((await HistoryAsync(student, string.Empty)).Items);
        Assert.Equal((false, (int?)null, (int?)null, (int?)null), (hidden.ResultsAvailable, hidden.CorrectCount, hidden.CqMarks, hidden.CqMaxMarks));

        // Released: the MCQ score and the CQ marks, apart (D3); never a comment, model answer or guide.
        var current = await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Get, $"{Tests}/{test.Id}", setup.Reviewer));
        await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Post, $"{Tests}/{test.Id}/release-results", setup.Reviewer, new TestActionRequest(current.Version)));
        Assert.Equal(new StudentTestProgress(1, 1, 0, 1, 1, 3, 5), (await SummaryAsync(student)).Classes[0].Totals.Tests);
        using var historyResponse = await Api.SendAsync(HttpMethod.Get, $"{Mine}/attempts", student);
        var body = await historyResponse.Content.ReadAsStringAsync();
        AssertNoQuestionContent(body);
        Assert.DoesNotContain("GRADER-COMMENT", body, StringComparison.Ordinal);
        Assert.DoesNotContain("MY-ANSWER", body, StringComparison.Ordinal);
        var shown = Assert.Single(Json<PagedResponse<StudentAttemptHistoryItemResponse>>(body).Items);
        Assert.Equal((true, (int?)1, (int?)1, (int?)3, (int?)5), (shown.ResultsAvailable, shown.CorrectCount, shown.McqQuestionCount, shown.CqMarks, shown.CqMaxMarks));
    }

    [Fact]
    public async Task Scope_IsTheSessionStudent_AndTheCurrentApprovedClasses_NoEntitlementNeeded_StaffAndAnonymousRefused_RequestsValidated()
    {
        var setup = await SetupAsync(Class12);
        var question = await PublishedQuestionAsync(setup, "Subject", setup.Subject);
        var quiz = await PublishedQuizAsync(setup, "Subject", setup.Subject, 1);
        var student = await StudentAsync(Class12, Class9);
        await SubmitQuizAsync(student, quiz.Id, attempt => attempt.Questions.Select(item =>
            new QuizAnswerInput(item.Position, [item.Options.First(option => Keys([question]).Contains(option.Id)).Id])).ToList());
        Assert.Equal([9, 12], (await SummaryAsync(student)).Classes.Select(summary => (int)summary.Grade));
        Assert.Equal(1, (await HistoryAsync(student, $"?classId={Class12}")).TotalCount);
        Assert.Equal(0, (await HistoryAsync(student, $"?classId={Class9}")).TotalCount);

        // Another Student of the class, without any entitlement (D5): sees the coverage, never the first Student's attempts.
        var other = await _kit.StudentAsync(Class12);
        var otherSummary = await SummaryAsync(other);
        Assert.Equal(new StudentPracticeProgress(1, 0, 0, 0), Assert.Single(otherSummary.Classes).Totals.Practice);
        Assert.Equal(0, (await HistoryAsync(other, string.Empty)).TotalCount);

        // A class outside the approved ones is not found, for the tree and the history filter.
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/progress/classes/{Class7}", student), HttpStatusCode.NotFound, AcademicErrorCodes.ClassNotFound);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/attempts?classId={Class7}", student), HttpStatusCode.NotFound, AcademicErrorCodes.ClassNotFound);

        // Revoked: the class and its history disappear at once.
        var approver = await TestSessions.CreateAsync(factory);
        TestClassAccess.Revoke(Api.Db, student.UserId, approver.UserId, Class12);
        Assert.Equal([9], (await SummaryAsync(student)).Classes.Select(summary => (int)summary.Grade));
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/progress/classes/{Class12}", student), HttpStatusCode.NotFound, AcademicErrorCodes.ClassNotFound);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/attempts?classId={Class12}", student), HttpStatusCode.NotFound, AcademicErrorCodes.ClassNotFound);
        Assert.Equal(0, (await HistoryAsync(student, string.Empty)).TotalCount);

        // No approved class: empty, never an error.
        var unapproved = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.ConfirmEmail(Api.Db, unapproved.UserId);
        Assert.Empty((await SummaryAsync(unapproved)).Classes);
        Assert.Equal(0, (await HistoryAsync(unapproved, string.Empty)).TotalCount);

        // Students only; sign-in required.
        foreach (var path in new[] { $"{Mine}/progress", $"{Mine}/progress/classes/{Class12}", $"{Mine}/attempts" })
        {
            await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, path, setup.Author), HttpStatusCode.Forbidden, "auth.forbidden");
            using var anonymous = await Api.SendAsync(HttpMethod.Get, path, null);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        }

        // Validation: exact kind names, page bounds, a real class id.
        foreach (var query in new[] { "?kind=quiz", "?kind=Lesson", "?pageSize=101", "?pageSize=0", "?page=0", $"?classId={Guid.Empty}" })
        {
            using var invalid = await Api.SendAsync(HttpMethod.Get, $"{Mine}/attempts{query}", student);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
    }

    // ---------------------------------------------------------------- helpers

    private sealed record Setup(TestSessions.SignedIn Author, TestSessions.SignedIn Reviewer, Guid Subject, Guid Chapter, Guid Topic, Guid Subtopic);

    /// <summary>Two quiz and exam managers (also content authors, reviewers and graders) and a published subject → chapter → topic → subtopic.</summary>
    private async Task<Setup> SetupAsync(Guid classId)
    {
        factory.Clock.Reset();
        var (author, reviewer) = await _kit.TwoAdminsAsync(classId);
        _kit.GrantAcademicAdmin(Permissions.ExamManage, Permissions.ExamGrade);
        var subject = _kit.PublishedSubject(classId);
        var chapter = _kit.PublishedChapter(subject);
        var topic = Api.InsertChild("topics", "chapter_id", chapter);
        Api.Db.Execute($"UPDATE academic.topics SET status = 'Published', published_at = now(), first_published_at = now() WHERE id = '{topic}'");
        var subtopic = Api.InsertChild("subtopics", "topic_id", topic);
        Api.Db.Execute($"UPDATE academic.subtopics SET status = 'Published', published_at = now(), first_published_at = now() WHERE id = '{subtopic}'");
        return new Setup(author, reviewer, subject, chapter, topic, subtopic);
    }

    private async Task<ContentItemDetailResponse> PublishedQuestionAsync(Setup setup, string kind, Guid anchor, bool reserve = false)
    {
        var question = await _kit.PublishAsync(setup.Author, setup.Reviewer,
            await _kit.CreateQuestionAsync(setup.Author, kind, anchor, $"Progress question {Guid.NewGuid()}", correct: [0], optionCount: 3));
        if (reserve)
        {
            await ReadAsync<QuestionReservationResponse>(await Api.SendAsync(HttpMethod.Put, $"{Tests}/question-reservations/{question.Item.Id}", setup.Author,
                new SetQuestionReservationRequest(true)));
        }

        return question;
    }

    private async Task<QuizResponse> PublishedQuizAsync(Setup setup, string kind, Guid anchor, int questions)
    {
        var quiz = await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Post, Quizzes, setup.Author,
            new CreateQuizRequest(kind, anchor, [new(_kit.DefaultLanguage, $"Progress quiz {Guid.NewGuid()}", null)], [new QuizRuleInput(null, questions)])),
            HttpStatusCode.Created);
        return await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Post, $"{Quizzes}/{quiz.Id}/publish", setup.Reviewer, new QuizActionRequest(quiz.Version)));
    }

    /// <summary>Created by the author, published by the reviewer; by default open now and closing in 10 minutes, one attempt.</summary>
    private async Task<TestResponse> PublishedTestAsync(
        Setup setup, string kind, Guid anchor, IReadOnlyList<ContentItemDetailResponse> questions, DateTimeOffset? opens = null, DateTimeOffset? closes = null)
    {
        var test = await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Post, Tests, setup.Author, new CreateTestRequest(
            kind, anchor, [new(_kit.DefaultLanguage, $"Progress test {Guid.NewGuid()}", null)], 5, opens ?? Now.AddMinutes(-1), closes ?? Now.AddMinutes(10), 1,
            questions.Select(question => question.Item.Id).ToList())), HttpStatusCode.Created);
        return await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Post, $"{Tests}/{test.Id}/publish", setup.Reviewer, new TestActionRequest(test.Version)));
    }

    private CqPartInput Part(int marks, int index) => new(
        marks,
        [new(_kit.DefaultLanguage, $"PROMPT-TEXT {index}")],
        [new(_kit.DefaultLanguage, $"SECRET-ANSWER {index}")],
        [new(_kit.DefaultLanguage, $"SECRET-GUIDE {index}")]);

    /// <summary>An approved Student with an entitlement for the classes (so non-preview items can be taken).</summary>
    private async Task<TestSessions.SignedIn> StudentAsync(params Guid[] classes)
    {
        var student = await _kit.StudentAsync(classes);
        foreach (var classId in classes)
        {
            factory.Entitlements.Grant(student.UserId, classId);
        }

        return student;
    }

    private async Task SubmitQuizAsync(TestSessions.SignedIn student, Guid quizId, Func<StudentQuizAttemptResponse, List<QuizAnswerInput>> answers)
    {
        var attempt = await ReadAsync<StudentQuizAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/quizzes/{quizId}/attempts", student));
        await ReadAsync<StudentQuizAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/quiz-attempts/{attempt.Id}/submit", student,
            new SubmitQuizAttemptRequest(answers(attempt))));
    }

    private async Task<StudentProgressSummaryResponse> SummaryAsync(TestSessions.SignedIn student)
    {
        using var response = await Api.SendAsync(HttpMethod.Get, $"{Mine}/progress", student);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        AssertNoQuestionContent(body);
        return Json<StudentProgressSummaryResponse>(body);
    }

    private async Task<StudentClassProgressResponse> ClassAsync(TestSessions.SignedIn student, Guid classId) =>
        await ReadAsync<StudentClassProgressResponse>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/progress/classes/{classId}", student));

    private async Task<PagedResponse<StudentAttemptHistoryItemResponse>> HistoryAsync(TestSessions.SignedIn student, string query) =>
        await ReadAsync<PagedResponse<StudentAttemptHistoryItemResponse>>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/attempts{query}", student));

    private static HashSet<Guid> Keys(IEnumerable<ContentItemDetailResponse> questions) =>
        questions.SelectMany(question => question.Versions.SelectMany(version => version.Question?.Options ?? []))
            .Where(option => option.IsCorrect).Select(option => option.Id).ToHashSet();

    /// <summary>No question text, option, explanation, CQ prompt, model answer or marking guide is ever in a progress response.</summary>
    private static void AssertNoQuestionContent(string body)
    {
        foreach (var secret in new[] { "Progress question", "Because ", "STEM-TEXT", "PROMPT-TEXT", "SECRET-ANSWER", "SECRET-GUIDE", "isCorrect", "explanation" })
        {
            Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static T Json<T>(string body) =>
        System.Text.Json.JsonSerializer.Deserialize<T>(body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
}

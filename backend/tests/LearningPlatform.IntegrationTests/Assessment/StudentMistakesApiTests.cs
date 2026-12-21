using System.Net;
using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Assessment;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Assessment;

/// <summary>
/// L8a "My mistakes and revision practice" (owner decisions 1–9, 2026-12-20) through the real API against a DISPOSABLE
/// database: one mistake per question version from every eligible wrong MCQ answer (repeated wrong answers update it),
/// resolved by a later correct answer and reopened by a later wrong one; test answers hidden until the release; revision
/// practice of open mistakes only (never a question reserved for tests, never a superseded version), graded like a
/// practice quiz and final once submitted; the practice access rules (entitlement or the free-preview exception); the
/// Student is the session's user and only current approved classes are read; never cached; the database guards the rules.
/// </summary>
public sealed class StudentMistakesApiTests(TimedTestApiFactory factory) : IClassFixture<TimedTestApiFactory>, IDisposable
{
    private const string Quizzes = "/api/v1/quizzes";
    private const string Tests = "/api/v1/tests";
    private const string Items = "/api/v1/content/items";
    private const string Questions = "/api/v1/content/questions";
    private const string Mine = "/api/v1/me";
    // Each fact has its own class (the facts share one disposable database, and a quiz draws on its whole anchor).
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
    public async Task Mistakes_ArePerVersion_ResolvedByALaterCorrectAnswer_ReopenedByAWrongOne_AndPractisedInRevision()
    {
        var setup = await SetupAsync(Class10);
        var q1 = await PublishedQuestionAsync(setup, setup.Chapter);
        var q2 = await PublishedQuestionAsync(setup, setup.Chapter);
        var quiz = await PublishedQuizAsync(setup, setup.Chapter, 2);
        var student = await StudentAsync(Class10);
        var keys = Keys([q1, q2]);
        var v1 = AssessmentTestKit.Version(q1, 1).Id;
        var v2 = AssessmentTestKit.Version(q2, 1).Id;

        var empty = Assert.Single((await SummaryAsync(student)).Classes);
        Assert.Equal((10, 0, 0, 0, (Guid?)null), ((int)empty.Grade, empty.Open, empty.Resolved, empty.Revisable, empty.InProgressRevisionAttemptId));

        // Two wrong submissions: still one mistake per version, its count updated (decision 3).
        await SubmitQuizAsync(student, quiz.Id, attempt => Answer(attempt.Questions, keys, correct: _ => false));
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        var lastQuiz = await SubmitQuizAsync(student, quiz.Id, attempt => Answer(attempt.Questions, keys, correct: _ => false));
        var list = await ListAsync(student, Class10, string.Empty);
        Assert.Equal(2, list.TotalCount);
        Assert.Equal([v1, v2], list.Items.Select(item => item.VersionId).Order());
        Assert.All(list.Items, item =>
        {
            Assert.Equal(("Open", 2, "Available", "Quiz", lastQuiz), (item.Status, item.WrongCount, item.Revision, item.LastWrongKind, item.LastWrongAttemptId));
            Assert.Null(item.ResolvedAt);
            Assert.StartsWith("Mistake question", item.Stem, StringComparison.Ordinal);
        });
        Assert.Equal((2, 0, 2), Counts(await SummaryAsync(student)));

        // Revision: the open mistakes, nothing of the key before submission; starting again resumes it.
        var revision = await StartRevisionAsync(student, Class10, 10);
        Assert.Equal(("InProgress", 2, 10), (revision.Status, revision.QuestionCount, (int)revision.Grade));
        Assert.All(revision.Questions, question => Assert.Equal(((bool?)null, (string?)null), (question.IsCorrect, question.Explanation)));
        Assert.All(revision.Questions, question => Assert.Null(question.CorrectOptionIds));
        Assert.Equal(revision.Id, (await StartRevisionAsync(student, Class10, 1)).Id);
        Assert.Equal(revision.Id, Assert.Single((await SummaryAsync(student)).Classes).InProgressRevisionAttemptId);

        // Submitted: q1 right, q2 wrong. q1 resolved; q2 still open, its latest wrong answer in the revision.
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        var q1Keys = Keys([q1]);
        var graded = await ReadAsync<StudentRevisionAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/revision-attempts/{revision.Id}/submit", student,
            new SubmitQuizAttemptRequest(Answer(revision.Questions, keys, correct: question => question.Options.Any(option => q1Keys.Contains(option.Id))))));
        Assert.Equal(("Submitted", (int?)1), (graded.Status, graded.CorrectCount));
        Assert.All(graded.Questions, question => Assert.NotNull(question.CorrectOptionIds));
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, $"{Mine}/revision-attempts/{revision.Id}/submit", student, new SubmitQuizAttemptRequest([])),
            HttpStatusCode.Conflict, AssessmentErrorCodes.RevisionAlreadySubmitted);
        var summary = Assert.Single((await SummaryAsync(student)).Classes);
        Assert.Equal((1, 1, 1, (Guid?)null), (summary.Open, summary.Resolved, summary.Revisable, summary.InProgressRevisionAttemptId));
        var resolved = Assert.Single((await ListAsync(student, Class10, "&status=Resolved")).Items);
        Assert.Equal((v1, graded.SubmittedAt, (string?)null), (resolved.VersionId, resolved.ResolvedAt, resolved.Revision));
        var open = Assert.Single((await ListAsync(student, Class10, "&status=Open")).Items);
        Assert.Equal((v2, 3, "Revision", revision.Id), (open.VersionId, open.WrongCount, open.LastWrongKind, open.LastWrongAttemptId));

        // A later correct quiz resolves both; a later wrong one reopens them (still one record each).
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        await SubmitQuizAsync(student, quiz.Id, attempt => Answer(attempt.Questions, keys, correct: _ => true));
        Assert.Equal((0, 2, 0), Counts(await SummaryAsync(student)));
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        await SubmitQuizAsync(student, quiz.Id, attempt => Answer(attempt.Questions, keys, correct: _ => false));
        Assert.Equal((2, 0, 2), Counts(await SummaryAsync(student)));
        Assert.Equal(2, (await ListAsync(student, Class10, string.Empty)).TotalCount);

        // q1 corrected (a new version) and q2 reserved for tests: neither can be practised (decisions 2 and 5).
        var copied = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, $"{Items}/{q1.Item.Id}/versions", setup.Author,
            new CreateContentVersionRequest(v1, q1.Item.Version)), HttpStatusCode.Created);
        var draft = AssessmentTestKit.Version(copied, 2);
        var saved = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Put, $"{Questions}/{q1.Item.Id}/versions/{draft.Id}", setup.Author,
            _kit.SaveRequest(draft.Version, "Mistake question corrected", correct: [1])));
        await _kit.ActAsync(setup.Reviewer, await _kit.ActAsync(setup.Author, saved, AssessmentTestKit.Version(saved, 2), "submit"), null, "approve-and-publish", 2);
        await ReadAsync<QuestionReservationResponse>(await Api.SendAsync(HttpMethod.Put, $"{Tests}/question-reservations/{q2.Item.Id}", setup.Author,
            new SetQuestionReservationRequest(true)));
        var states = (await ListAsync(student, Class10, string.Empty)).Items.ToDictionary(item => item.VersionId, item => item.Revision);
        Assert.Equal(("Updated", "Unavailable"), (states[v1], states[v2]));
        Assert.Equal((2, 0, 0), Counts(await SummaryAsync(student)));
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, $"{Mine}/revision-attempts", student, new StartRevisionRequest(Class10, 5)),
            HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.RevisionNoQuestions);

        // The database: a revision never pins a reserved question or a version the Student never got wrong; nothing is deleted.
        Assert.Contains("never offered in revision", _kit.DbError(InsertRevisionSql(student.UserId, Class10, q2.Item.Id, v2, AssessmentTestKit.Version(q2, 1))), StringComparison.Ordinal);
        var never = await PublishedQuestionAsync(setup, setup.Chapter);
        Assert.Contains("answered wrongly", _kit.DbError(InsertRevisionSql(student.UserId, Class10, never.Item.Id, AssessmentTestKit.Version(never, 1).Id, AssessmentTestKit.Version(never, 1))),
            StringComparison.Ordinal);
        Assert.Contains("not allowed", _kit.DbError($"DELETE FROM assessment.revision_attempts WHERE id = '{revision.Id}'"), StringComparison.Ordinal);
        Assert.Contains("changes only once", _kit.DbError($"UPDATE assessment.revision_attempts SET correct_count = 0 WHERE id = '{revision.Id}'"), StringComparison.Ordinal);
        Assert.Contains("written once", _kit.DbError($"UPDATE assessment.revision_attempt_questions SET is_correct = NOT is_correct WHERE attempt_id = '{revision.Id}'"),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task TestMistakes_StayHiddenUntilTheResultsAreReleased_AndReservedQuestionsAreNeverRevised()
    {
        var setup = await SetupAsync(Class11);
        var grader = await _kit.AdminAsync(Class11);
        var reserved = new[] { await PublishedQuestionAsync(setup, setup.Subject, reserve: true), await PublishedQuestionAsync(setup, setup.Subject, reserve: true) };
        var mcqOnly = await PublishedTestAsync(setup, reserved);
        var student = await StudentAsync(Class11);
        var keys = Keys(reserved);

        // An MCQ-only test, both answers wrong: nothing until the window closes (decision 4).
        var attempt = await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/tests/{mcqOnly.Id}/attempts", student));
        foreach (var question in attempt.Questions)
        {
            await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Put, $"{Mine}/test-attempts/{attempt.Id}/answers/{question.Position}", student,
                new SaveTestAnswerRequest([question.Options.First(option => !keys.Contains(option.Id)).Id])));
        }

        await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/test-attempts/{attempt.Id}/submit", student));
        Assert.Equal((0, 0, 0), Counts(await SummaryAsync(student)));
        Assert.Equal(0, (await ListAsync(student, Class11, string.Empty)).TotalCount);

        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        var shown = await ListAsync(student, Class11, string.Empty);
        Assert.Equal(2, shown.TotalCount);
        Assert.All(shown.Items, item => Assert.Equal(("Open", "Test", attempt.Id, "Unavailable"), (item.Status, item.LastWrongKind, item.LastWrongAttemptId, item.Revision)));
        Assert.Equal((2, 0, 0), Counts(await SummaryAsync(student)));
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, $"{Mine}/revision-attempts", student, new StartRevisionRequest(Class11, 5)),
            HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.RevisionNoQuestions);

        // A test with a CQ: its wrong MCQ answer stays hidden after the close, even graded, until the explicit release; a CQ is never a mistake.
        factory.Clock.Reset();
        var mcq = await PublishedQuestionAsync(setup, setup.Subject, reserve: true);
        var cq = await _kit.PublishAsync(setup.Author, setup.Reviewer, await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, "/api/v1/content/cq-questions",
            setup.Author, new CreateCqQuestionRequest("Subject", setup.Subject, [new(_kit.DefaultLanguage, "Mistake CQ", "CQ stem")], "Medium", [], [Part(3, 0)])), HttpStatusCode.Created));
        var withCq = await PublishedTestAsync(setup, [mcq, cq]);
        var cqAttempt = await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/tests/{withCq.Id}/attempts", student));
        var mcqQuestion = cqAttempt.Questions.Single(question => question.ContentType == "McqQuestion");
        var cqQuestion = cqAttempt.Questions.Single(question => question.ContentType == "CqQuestion");
        await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Put, $"{Mine}/test-attempts/{cqAttempt.Id}/answers/{mcqQuestion.Position}", student,
            new SaveTestAnswerRequest([mcqQuestion.Options.First(option => !Keys([mcq]).Contains(option.Id)).Id])));
        await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Put,
            $"{Mine}/test-attempts/{cqAttempt.Id}/cq-answers/{cqQuestion.Position}/parts/{cqQuestion.CqParts![0].PartId}", student, new SaveTestCqAnswerRequest("MY-ANSWER")));
        await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/test-attempts/{cqAttempt.Id}/submit", student));
        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        await ReadAsync<GradingAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"/api/v1/grading/attempts/{cqAttempt.Id}/claim", grader));
        await ReadAsync<GradingAttemptResponse>(await Api.SendAsync(HttpMethod.Put, $"/api/v1/grading/attempts/{cqAttempt.Id}/parts/{cqQuestion.CqParts[0].PartId}", grader,
            new GradeCqPartRequest(0, null)));
        Assert.Equal(2, (await ListAsync(student, Class11, string.Empty)).TotalCount);

        var current = await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Get, $"{Tests}/{withCq.Id}", setup.Reviewer));
        await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Post, $"{Tests}/{withCq.Id}/release-results", setup.Reviewer, new TestActionRequest(current.Version)));
        var released = await ListAsync(student, Class11, string.Empty);
        Assert.Equal(3, released.TotalCount);
        Assert.Contains(released.Items, item => item.VersionId == AssessmentTestKit.Version(mcq, 1).Id && item.LastWrongAttemptId == cqAttempt.Id);
        Assert.DoesNotContain(released.Items, item => item.ItemId == cq.Item.Id);
    }

    [Fact]
    public async Task Access_FollowsThePracticeRules_TheSessionStudent_AndTheCurrentApprovedClasses()
    {
        var setup = await SetupAsync(Class12);
        var question = await PublishedQuestionAsync(setup, setup.Subject);
        var quiz = await SetPreviewAsync(setup, await PublishedQuizAsync(setup, setup.Subject, 1), true);
        // No entitlement: only the free preview quiz can be taken, and its mistakes revised (decision 6).
        var student = await _kit.StudentAsync(Class12, Class7);
        var keys = Keys([question]);
        await SubmitQuizAsync(student, quiz.Id, attempt => Answer(attempt.Questions, keys, correct: _ => false));
        var mistake = Assert.Single((await ListAsync(student, Class12, string.Empty)).Items);
        Assert.Equal("Available", mistake.Revision);
        var revision = await StartRevisionAsync(student, Class12, 3);
        Assert.Equal(1, revision.QuestionCount);

        // Another Student sees nothing of it.
        var other = await _kit.StudentAsync(Class12);
        Assert.Equal(0, (await ListAsync(other, Class12, string.Empty)).TotalCount);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/revision-attempts/{revision.Id}", other), HttpStatusCode.NotFound, AssessmentErrorCodes.RevisionNotFound);

        // The preview ends: the unsubmitted revision and new ones need a subscription; the log stays readable.
        await SetPreviewAsync(setup, await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Get, $"{Quizzes}/{quiz.Id}", setup.Reviewer)), false);
        Assert.Equal("Locked", Assert.Single((await ListAsync(student, Class12, string.Empty)).Items).Revision);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/revision-attempts/{revision.Id}", student), HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, $"{Mine}/revision-attempts/{revision.Id}/submit", student, new SubmitQuizAttemptRequest([])),
            HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);
        // Starting again never resumes it past that check (review finding 1).
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, $"{Mine}/revision-attempts", student, new StartRevisionRequest(Class12, 1)),
            HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);
        factory.Entitlements.Grant(student.UserId, Class12);
        var submitted = await ReadAsync<StudentRevisionAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/revision-attempts/{revision.Id}/submit", student,
            new SubmitQuizAttemptRequest(Answer(revision.Questions, keys, correct: _ => true))));
        Assert.Equal((int?)1, submitted.CorrectCount);
        Assert.Equal("Resolved", Assert.Single((await ListAsync(student, Class12, string.Empty)).Items).Status);

        // Classes outside the approved ones are not found; a revoked class disappears at once, with its revisions.
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/mistakes?classId={AcademicReferenceData.ClassId(8)}", student),
            HttpStatusCode.NotFound, AcademicErrorCodes.ClassNotFound);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, $"{Mine}/revision-attempts", student, new StartRevisionRequest(AcademicReferenceData.ClassId(8), 1)),
            HttpStatusCode.NotFound, AcademicErrorCodes.ClassNotFound);
        var approver = await TestSessions.CreateAsync(factory);
        TestClassAccess.Revoke(Api.Db, student.UserId, approver.UserId, Class12);
        Assert.Equal([7], (await SummaryAsync(student)).Classes.Select(summary => (int)summary.Grade));
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/mistakes?classId={Class12}", student), HttpStatusCode.NotFound, AcademicErrorCodes.ClassNotFound);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/revision-attempts/{revision.Id}", student), HttpStatusCode.NotFound, AssessmentErrorCodes.RevisionNotFound);

        // Students only; sign-in required.
        foreach (var path in new[] { $"{Mine}/mistakes/summary", $"{Mine}/mistakes?classId={Class12}", $"{Mine}/revision-attempts/{revision.Id}" })
        {
            await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, path, setup.Author), HttpStatusCode.Forbidden, "auth.forbidden");
            using var anonymous = await Api.SendAsync(HttpMethod.Get, path, null);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        }

        // Validation: a class is required; exact status names; page bounds; 1–50 questions; no unknown fields.
        foreach (var query in new[] { string.Empty, $"?classId={Guid.Empty}", $"?classId={Class7}&status=open", $"?classId={Class7}&pageSize=101", $"?classId={Class7}&page=0" })
        {
            using var invalid = await Api.SendAsync(HttpMethod.Get, $"{Mine}/mistakes{query}", student);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        foreach (var count in new[] { 0, 51 })
        {
            using var invalid = await Api.SendAsync(HttpMethod.Post, $"{Mine}/revision-attempts", student, new StartRevisionRequest(Class7, count));
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        using var unknown = await Api.SendRawAsync(HttpMethod.Post, $"{Mine}/revision-attempts", student, $$"""{"classId":"{{Class7}}","questionCount":1,"extra":1}""");
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }

    [Fact]
    public async Task ArchivingAPreviewQuiz_EndsItsFreePreviewException()
    {
        var setup = await SetupAsync(Class9);
        var question = await PublishedQuestionAsync(setup, setup.Subject);
        var quiz = await SetPreviewAsync(setup, await PublishedQuizAsync(setup, setup.Subject, 1), true);
        var student = await _kit.StudentAsync(Class9);
        await SubmitQuizAsync(student, quiz.Id, attempt => Answer(attempt.Questions, Keys([question]), correct: _ => false));
        Assert.Equal("Available", Assert.Single((await ListAsync(student, Class9, string.Empty)).Items).Revision);

        // The preview quiz is archived: the exception ends (review finding 4). Archiving clears the flag and an archived
        // quiz is final, so the flag cannot come back. (The query's Published check is a redundant safeguard that this
        // test does not exercise on its own.)
        var archived = await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Post, $"{Quizzes}/{quiz.Id}/archive", setup.Reviewer,
            new QuizActionRequest((await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Get, $"{Quizzes}/{quiz.Id}", setup.Reviewer))).Version)));
        Assert.Equal(("Archived", false), (archived.Status, archived.IsPreview));
        Assert.Contains("an Archived quiz is final", _kit.DbError($"UPDATE assessment.quizzes SET is_preview = true WHERE id = '{quiz.Id}'"),
            StringComparison.Ordinal);
        var mistake = Assert.Single((await ListAsync(student, Class9, string.Empty)).Items);
        Assert.Equal(("Open", "Locked"), (mistake.Status, mistake.Revision));
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, $"{Mine}/revision-attempts", student, new StartRevisionRequest(Class9, 1)),
            HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);

        // With an entitlement the same mistake is practised.
        factory.Entitlements.Grant(student.UserId, Class9);
        Assert.Equal(1, (await StartRevisionAsync(student, Class9, 1)).QuestionCount);
    }

    // ---------------------------------------------------------------- helpers

    private sealed record Setup(TestSessions.SignedIn Author, TestSessions.SignedIn Reviewer, Guid Subject, Guid Chapter);

    private async Task<Setup> SetupAsync(Guid classId)
    {
        factory.Clock.Reset();
        var (author, reviewer) = await _kit.TwoAdminsAsync(classId);
        _kit.GrantAcademicAdmin(Permissions.ExamManage, Permissions.ExamGrade, Permissions.ContentPreview);
        var subject = _kit.PublishedSubject(classId);
        return new Setup(author, reviewer, subject, _kit.PublishedChapter(subject));
    }

    private async Task<ContentItemDetailResponse> PublishedQuestionAsync(Setup setup, Guid anchor, bool reserve = false)
    {
        var kind = anchor == setup.Subject ? "Subject" : "Chapter";
        var question = await _kit.PublishAsync(setup.Author, setup.Reviewer,
            await _kit.CreateQuestionAsync(setup.Author, kind, anchor, $"Mistake question {Guid.NewGuid()}", correct: [0], optionCount: 3));
        if (reserve)
        {
            await ReadAsync<QuestionReservationResponse>(await Api.SendAsync(HttpMethod.Put, $"{Tests}/question-reservations/{question.Item.Id}", setup.Author,
                new SetQuestionReservationRequest(true)));
        }

        return question;
    }

    private async Task<QuizResponse> PublishedQuizAsync(Setup setup, Guid anchor, int questions)
    {
        var kind = anchor == setup.Subject ? "Subject" : "Chapter";
        var quiz = await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Post, Quizzes, setup.Author,
            new CreateQuizRequest(kind, anchor, [new(_kit.DefaultLanguage, $"Mistake quiz {Guid.NewGuid()}", null)], [new QuizRuleInput(null, questions)])),
            HttpStatusCode.Created);
        return await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Post, $"{Quizzes}/{quiz.Id}/publish", setup.Reviewer, new QuizActionRequest(quiz.Version)));
    }

    private async Task<QuizResponse> SetPreviewAsync(Setup setup, QuizResponse quiz, bool preview) =>
        await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Put, $"{Quizzes}/{quiz.Id}/preview", setup.Reviewer, new SetQuizPreviewRequest(preview, quiz.Version)));

    /// <summary>On the subject; open now and closing in 10 minutes; one attempt.</summary>
    private async Task<TestResponse> PublishedTestAsync(Setup setup, IReadOnlyList<ContentItemDetailResponse> questions)
    {
        var test = await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Post, Tests, setup.Author, new CreateTestRequest(
            "Subject", setup.Subject, [new(_kit.DefaultLanguage, $"Mistake test {Guid.NewGuid()}", null)], 5, Now.AddMinutes(-1), Now.AddMinutes(10), 1,
            questions.Select(question => question.Item.Id).ToList())), HttpStatusCode.Created);
        return await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Post, $"{Tests}/{test.Id}/publish", setup.Reviewer, new TestActionRequest(test.Version)));
    }

    private CqPartInput Part(int marks, int index) => new(
        marks, [new(_kit.DefaultLanguage, $"Prompt {index}")], [new(_kit.DefaultLanguage, $"Answer {index}")], [new(_kit.DefaultLanguage, $"Guide {index}")]);

    /// <summary>An approved Student with an entitlement for the classes.</summary>
    private async Task<TestSessions.SignedIn> StudentAsync(params Guid[] classes)
    {
        var student = await _kit.StudentAsync(classes);
        foreach (var classId in classes)
        {
            factory.Entitlements.Grant(student.UserId, classId);
        }

        return student;
    }

    private static List<QuizAnswerInput> Answer(IReadOnlyList<StudentQuizQuestionResponse> questions, HashSet<Guid> keys, Func<StudentQuizQuestionResponse, bool> correct) =>
        questions.Select(question => new QuizAnswerInput(question.Position,
            [question.Options.First(option => keys.Contains(option.Id) == correct(question)).Id])).ToList();

    private async Task<Guid> SubmitQuizAsync(TestSessions.SignedIn student, Guid quizId, Func<StudentQuizAttemptResponse, List<QuizAnswerInput>> answers)
    {
        var attempt = await ReadAsync<StudentQuizAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/quizzes/{quizId}/attempts", student));
        await ReadAsync<StudentQuizAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/quiz-attempts/{attempt.Id}/submit", student,
            new SubmitQuizAttemptRequest(answers(attempt))));
        return attempt.Id;
    }

    private async Task<StudentRevisionAttemptResponse> StartRevisionAsync(TestSessions.SignedIn student, Guid classId, int count)
    {
        using var response = await Api.SendAsync(HttpMethod.Post, $"{Mine}/revision-attempts", student, new StartRevisionRequest(classId, count));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return await ReadAsync<StudentRevisionAttemptResponse>(response);
    }

    private async Task<StudentMistakeSummaryResponse> SummaryAsync(TestSessions.SignedIn student)
    {
        using var response = await Api.SendAsync(HttpMethod.Get, $"{Mine}/mistakes/summary", student);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return await ReadAsync<StudentMistakeSummaryResponse>(response);
    }

    private static (int Open, int Resolved, int Revisable) Counts(StudentMistakeSummaryResponse summary)
    {
        var only = Assert.Single(summary.Classes);
        return (only.Open, only.Resolved, only.Revisable);
    }

    /// <summary>The mistake log; never the options, the key or the explanation.</summary>
    private async Task<PagedResponse<StudentMistakeResponse>> ListAsync(TestSessions.SignedIn student, Guid classId, string query)
    {
        using var response = await Api.SendAsync(HttpMethod.Get, $"{Mine}/mistakes?classId={classId}{query}", student);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        foreach (var secret in new[] { "Because ", "isCorrect", "explanation", "options", "MY-ANSWER" })
        {
            Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);
        }

        return System.Text.Json.JsonSerializer.Deserialize<PagedResponse<StudentMistakeResponse>>(body,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
    }

    private static HashSet<Guid> Keys(IEnumerable<ContentItemDetailResponse> questions) =>
        questions.SelectMany(question => question.Versions.SelectMany(version => version.Question?.Options ?? []))
            .Where(option => option.IsCorrect).Select(option => option.Id).ToHashSet();

    /// <summary>A direct insert of a new revision attempt with one question (to show what the database refuses).</summary>
    private static string InsertRevisionSql(Guid studentId, Guid classId, Guid itemId, Guid versionId, ContentVersionResponse version)
    {
        var attemptId = Guid.CreateVersion7();
        var order = string.Join(",", version.Question!.Options.Select(option => option.Id));
        return $$"""
            INSERT INTO assessment.revision_attempts (id, student_id, class_id, status, question_count, started_at)
            VALUES ('{{attemptId}}', '{{studentId}}', '{{classId}}', 'InProgress', 1, now());
            INSERT INTO assessment.revision_attempt_questions (attempt_id, position, item_id, version_id, option_order)
            VALUES ('{{attemptId}}', 1, '{{itemId}}', '{{versionId}}', ARRAY['{{order.Replace(",", "','", StringComparison.Ordinal)}}']::uuid[]);
            """;
    }
}

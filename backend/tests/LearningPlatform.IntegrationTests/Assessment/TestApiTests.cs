using System.Net;
using LearningPlatform.Application.Assessment;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Subscription;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Content;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Assessment;

/// <summary>The API with test entitlements (none by default) and an adjustable clock (test windows and deadlines).</summary>
public sealed class TimedTestApiFactory : ContainersApiFactory
{
    public TestTimeProvider Clock { get; } = new();

    public TestEntitlements Entitlements { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISubscriptionEntitlements>();
            services.AddSingleton<ISubscriptionEntitlements>(Entitlements);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    }
}

/// <summary>
/// L6.1 timed and scheduled MCQ tests (owner decisions of 2026-12-15) through the real API against a DISPOSABLE database:
/// the admin lifecycle (exam.manage, Draft-only edits by the author, publish by another exam manager, publish checks,
/// version pinning, unpublish only without attempts, archive, audit), question reservations (excluded from practice
/// quizzes, release refused while an open test uses them), and the Student side (window, attempt limit, server deadline
/// with no grace period, autosave, finishing at the deadline with the saved answers, nothing released before the window
/// closes, class isolation and attempt ownership, concurrent starts and submits).
/// </summary>
public sealed class TestApiTests(TimedTestApiFactory factory) : IClassFixture<TimedTestApiFactory>, IDisposable
{
    private const string Tests = "/api/v1/tests";
    private const string Mine = "/api/v1/me";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AssessmentTestKit _kit = new(factory);

    private AcademicTestClient Api => _kit.Api;

    private DateTimeOffset Now => factory.Clock.GetUtcNow();

    public void Dispose() => factory.Clock.Reset();

    [Fact]
    public async Task Test_Lifecycle_AuthorEdits_ReviewerPublishesAndPins_UnpublishWithoutAttempts_Archive_Audited()
    {
        var (author, reviewer, subject, questions) = await SetupAsync(Class6, 2, reserve: false);
        var test = await CreateAsync(author, subject, "Weekly test", questions);
        Assert.Equal(("Draft", 2, 0), (test.Status, test.QuestionCount, test.AttemptCount));
        Assert.All(test.Questions, question => Assert.Equal(((Guid?)null, false), (question.VersionId, question.IsReserved)));

        // The author never publishes; the reviewer needs every question reserved first.
        await AssertProblemAsync(await ActionAsync(author, test, "publish"), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestSelfPublishForbidden);
        await AssertProblemAsync(await ActionAsync(reviewer, test, "publish"), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestQuestionNotReserved);
        await ReserveAllAsync(author, questions);
        // Only the author edits the Draft.
        await AssertProblemAsync(await UpdateRawAsync(reviewer, test, "Edited", questions), HttpStatusCode.Forbidden, AssessmentErrorCodes.TestAuthorOnly);
        test = await ReadAsync<TestResponse>(await UpdateRawAsync(author, test, "Weekly test v2", questions.Reverse().ToArray()));
        Assert.Equal(questions.Reverse().Select(question => question.Item.Id), test.Questions.Select(question => question.ItemId));

        var published = await ReadAsync<TestResponse>(await ActionAsync(reviewer, test, "publish"));
        Assert.Equal(("Published", reviewer.UserId), (published.Status, published.PublishedBy));
        Assert.All(published.Questions, question => Assert.Equal(question.PublishedVersionId, question.VersionId));
        Assert.All(published.Questions, question => Assert.NotNull(question.VersionId));
        await AssertProblemAsync(await UpdateRawAsync(author, published, "X", questions), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestNotEditable);
        await AssertProblemAsync(await ActionAsync(author, test, "unpublish"), HttpStatusCode.Conflict, AssessmentErrorCodes.TestVersionConflict);

        // No attempt yet: unpublish returns it to Draft and releases the pins; republishing needs a reviewer again.
        var draft = await ReadAsync<TestResponse>(await ActionAsync(author, published, "unpublish"));
        Assert.Equal(("Draft", (Guid?)null), (draft.Status, draft.PublishedBy));
        Assert.All(draft.Questions, question => Assert.Null(question.VersionId));
        var republished = await ReadAsync<TestResponse>(await ActionAsync(reviewer, draft, "publish"));
        var archived = await ReadAsync<TestResponse>(await ActionAsync(author, republished, "archive"));
        Assert.Equal("Archived", archived.Status);
        Assert.Contains("an Archived test is final", _kit.DbError($"UPDATE assessment.tests SET status = 'Draft' WHERE id = '{test.Id}'"), StringComparison.Ordinal);
        Assert.Contains("is not allowed", _kit.DbError($"DELETE FROM assessment.tests WHERE id = '{test.Id}'"), StringComparison.Ordinal);
        Assert.Contains("only while the test is a Draft", _kit.DbError($"UPDATE assessment.test_questions SET position = position WHERE test_id = '{test.Id}'"), StringComparison.Ordinal);

        Assert.Equal(
            ["assessment.test_created", "assessment.test_updated", "assessment.test_published", "assessment.test_unpublished", "assessment.test_published", "assessment.test_archived"],
            Api.Db.Column($"SELECT action FROM audit.audit_logs WHERE entity_type = 'test' AND entity_id = '{test.Id}' ORDER BY occurred_at, id"));
    }

    [Fact]
    public async Task Test_PublishChecks_QuestionsOfTheClass_PublishedAndVisible_AWindowNotClosed_DatabaseRequiresPinnedReservedQuestions()
    {
        var (author, reviewer, subject, questions) = await SetupAsync(Class6, 1);

        // Create: only active MCQ questions of the class (a Class 9 question or a text note is refused).
        var otherSubject = _kit.PublishedSubject(Class9);
        var otherAdmin = await _kit.AdminAsync(Class9);
        var foreign = await _kit.CreateQuestionAsync(otherAdmin, "Subject", otherSubject, $"Foreign {Guid.NewGuid()}");
        await AssertProblemAsync(await CreateRawAsync(author, subject, "Foreign", [foreign.Item.Id]), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestQuestionInvalid);
        await AssertProblemAsync(await CreateRawAsync(author, subject, "Unknown", [Guid.NewGuid()]), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestQuestionInvalid);
        // Shape: a window that closes before it opens, a duration out of range, repeated questions.
        await AssertProblemAsync(await CreateRawAsync(author, subject, "Window", [questions[0].Item.Id], opens: Now.AddMinutes(5), closes: Now), HttpStatusCode.BadRequest, "validation.failed");
        await AssertProblemAsync(await CreateRawAsync(author, subject, "Duration", [questions[0].Item.Id], duration: 0), HttpStatusCode.BadRequest, "validation.failed");
        await AssertProblemAsync(await CreateRawAsync(author, subject, "Twice", [questions[0].Item.Id, questions[0].Item.Id]), HttpStatusCode.BadRequest, "validation.failed");

        // A Draft question in the test: not publishable until it is published.
        var draftQuestion = await _kit.CreateQuestionAsync(author, "Subject", subject, $"Draft {Guid.NewGuid()}");
        await Reserve(author, draftQuestion.Item.Id, true);
        var withDraft = await CreateAsync(author, subject, "With draft", [questions[0], draftQuestion]);
        await AssertProblemAsync(await ActionAsync(reviewer, withDraft, "publish"), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestQuestionUnavailable);

        // A question outside the anchor's subtree is unavailable for it.
        var sibling = _kit.PublishedSubject(Class6);
        await AssertProblemAsync(await ActionAsync(reviewer, await CreateAsync(author, sibling, "Elsewhere", questions), "publish"),
            HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestQuestionUnavailable);

        // The window must not have closed yet.
        var late = await CreateAsync(author, subject, "Late", questions, opens: Now.AddMinutes(-10), closes: Now.AddMinutes(-1));
        await AssertProblemAsync(await ActionAsync(reviewer, late, "publish"), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestWindowPassed);

        // The database refuses a publish without pins, and the author as publisher.
        var direct = await CreateAsync(author, subject, "Direct", questions);
        Assert.Contains("every question pinned", _kit.DbError(
            $"UPDATE assessment.tests SET status = 'Published', published_at = now(), published_by = '{reviewer.UserId}' WHERE id = '{direct.Id}'"), StringComparison.Ordinal);
        Assert.NotEmpty(_kit.DbError(
            $"UPDATE assessment.tests SET status = 'Published', published_at = now(), published_by = created_by WHERE id = '{direct.Id}'"));
    }

    [Fact]
    public async Task Reservation_KeepsAQuestionOutOfPractice_AndStaysWhileAnOpenTestUsesIt()
    {
        var (author, reviewer, subject, questions) = await SetupAsync(Class6, 2, reserve: false);
        _kit.GrantAcademicAdmin(Permissions.QuizManage);
        var quiz = await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Post, "/api/v1/quizzes", author,
            new CreateQuizRequest("Subject", subject, [new(_kit.DefaultLanguage, "Practice", null)], [new(null, 2)])), HttpStatusCode.Created);
        Assert.Equal(2, quiz.Rules[0].Available);

        var reserved = await Reserve(author, questions[0].Item.Id, true);
        Assert.True(reserved.IsReserved);
        quiz = await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Get, $"/api/v1/quizzes/{quiz.Id}", author));
        Assert.Equal(1, quiz.Rules[0].Available);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, $"/api/v1/quizzes/{quiz.Id}/publish", reviewer, new QuizActionRequest(quiz.Version)),
            HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.QuizNotEnoughQuestions);

        // The candidates of the anchor show both, with their reservation.
        var candidates = await ReadAsync<List<TestQuestionCandidateResponse>>(await Api.SendAsync(HttpMethod.Get, $"{Tests}/question-candidates?anchorKind=Subject&anchorId={subject}", author));
        Assert.Equal([true, false], candidates.OrderBy(row => row.ItemId == questions[0].Item.Id ? 0 : 1).Select(row => row.IsReserved));

        // Used by a published test whose window is open: not released (API and database); free again after it closes.
        await Reserve(author, questions[1].Item.Id, true);
        var test = await PublishAsync(author, reviewer, subject, questions, closes: Now.AddMinutes(5));
        await AssertProblemAsync(await ReserveRawAsync(author, questions[0].Item.Id, false), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.ReservationInUse);
        Assert.Contains("stays reserved", _kit.DbError(
            $"UPDATE assessment.reserved_questions SET is_reserved = false, changed_at = now() WHERE item_id = '{questions[0].Item.Id}'"), StringComparison.Ordinal);
        factory.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.False((await Reserve(author, questions[0].Item.Id, false)).IsReserved);
        Assert.Contains("is not allowed", _kit.DbError($"DELETE FROM assessment.reserved_questions WHERE item_id = '{questions[1].Item.Id}'"), StringComparison.Ordinal);
        // A text note is never reserved; another class is not found.
        var note = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, "/api/v1/content/items", author,
            new CreateTextNoteRequest("Subject", subject, [new(_kit.DefaultLanguage, "Note", "Body")])), HttpStatusCode.Created);
        await AssertProblemAsync(await ReserveRawAsync(author, note.Item.Id, true), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.ReservationNotAQuestion);
        var outsider = await _kit.AdminAsync(Class9);
        await AssertProblemAsync(await ReserveRawAsync(outsider, questions[1].Item.Id, false), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);

        Assert.Equal(["assessment.question_reserved", "assessment.question_released"],
            Api.Db.Column($"SELECT action FROM audit.audit_logs WHERE entity_type = 'question_reservation' AND entity_id = '{questions[0].Item.Id}' ORDER BY occurred_at, id"));
        Assert.NotNull(test);
    }

    [Fact]
    public async Task Student_Window_Access_TakesAnAttempt_NothingIsReleasedBeforeTheWindowCloses()
    {
        var (author, reviewer, subject, questions) = await SetupAsync(Class6, 2, correct: [[0], [0, 1]]);
        var upcoming = await PreviewAsync(author, await PublishAsync(author, reviewer, subject, questions, title: "Upcoming", opens: Now.AddMinutes(3), closes: Now.AddMinutes(9)));
        var open = await PreviewAsync(author, await PublishAsync(author, reviewer, subject, questions, title: "Open", closes: Now.AddMinutes(9)));
        var locked = await PublishAsync(author, reviewer, subject, questions, title: "Locked", closes: Now.AddMinutes(9));
        var student = await _kit.StudentAsync(Class6);
        var other = await _kit.StudentAsync(Class9);

        var list = await ListAsync(student, subject);
        Assert.Equal([("Open", "Preview"), ("Open", "Locked"), ("Upcoming", "Preview")],
            list.Items.Select(row => (row.State, row.Access)));
        Assert.All(list.Items, row => Assert.Equal((false, (StudentTestResultSummary?)null, 0), (row.ResultsReleased, row.LastResult, row.AttemptsUsed)));

        await AssertProblemAsync(await StartRawAsync(student, upcoming.Id), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestNotOpen);
        await AssertProblemAsync(await StartRawAsync(student, locked.Id), HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);
        await AssertProblemAsync(await StartRawAsync(other, open.Id), HttpStatusCode.NotFound, AssessmentErrorCodes.TestNotFound);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/tests?anchorKind=Subject&anchorId={subject}", other), HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
        var staff = await _kit.AdminAsync(Class6);
        await AssertProblemAsync(await StartRawAsync(staff, open.Id), HttpStatusCode.Forbidden, "auth.forbidden");

        // Started: the questions and options in this attempt's order, never the key.
        using var started = await StartRawAsync(student, open.Id);
        var body = await started.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        Assert.DoesNotContain("Because", body, StringComparison.Ordinal);
        var attempt = Json<StudentTestAttemptResponse>(body);
        Assert.Equal(("InProgress", 1, false, (int?)null), (attempt.Status, attempt.AttemptNumber, attempt.ResultsReleased, attempt.CorrectCount));
        Assert.Equal(open.ClosesAt, attempt.ResultsAvailableAt);
        Assert.Equal(attempt.StartedAt.AddMinutes(5), attempt.DeadlineAt);
        Assert.All(attempt.Questions, question => Assert.Equal(((bool?)null, (IReadOnlyList<Guid>?)null, (string?)null, 0),
            (question.IsCorrect, question.CorrectOptionIds, question.Explanation, question.SelectedOptionIds.Count)));
        Assert.Equal(attempt.Id, (await StartAsync(student, open.Id)).Id); // resumes

        // Autosave: replace, clear, invalid answers refused.
        var keys = Keys(questions);
        var single = attempt.Questions.Single(question => !question.SelectMultiple);
        var multiple = attempt.Questions.Single(question => question.SelectMultiple);
        var wrong = single.Options.First(option => !keys.Contains(option.Id)).Id;
        var right = multiple.Options.Where(option => keys.Contains(option.Id)).Select(option => option.Id).ToList();
        await AssertProblemAsync(await SaveRawAsync(student, attempt.Id, single.Position, single.Options.Take(2).Select(option => option.Id).ToList()),
            HttpStatusCode.BadRequest, AssessmentErrorCodes.TestAttemptInvalidAnswer);
        await AssertProblemAsync(await SaveRawAsync(student, attempt.Id, single.Position, [Guid.NewGuid()]), HttpStatusCode.BadRequest, AssessmentErrorCodes.TestAttemptInvalidAnswer);
        await AssertProblemAsync(await SaveRawAsync(student, attempt.Id, 99, []), HttpStatusCode.BadRequest, AssessmentErrorCodes.TestAttemptInvalidAnswer);
        await Save(student, attempt.Id, single.Position, [wrong]);
        Assert.Empty((await Save(student, attempt.Id, single.Position, [])).Questions.Single(question => question.Position == single.Position).SelectedOptionIds);
        await Save(student, attempt.Id, single.Position, [wrong]);
        var saved = await Save(student, attempt.Id, multiple.Position, right);
        Assert.Equal(right.Order(), saved.Questions.Single(question => question.Position == multiple.Position).SelectedOptionIds.Order());
        // Another Student never sees or changes it.
        var classmate = await _kit.StudentAsync(Class6);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", classmate), HttpStatusCode.NotFound, AssessmentErrorCodes.TestAttemptNotFound);
        await AssertProblemAsync(await SaveRawAsync(classmate, attempt.Id, single.Position, []), HttpStatusCode.NotFound, AssessmentErrorCodes.TestAttemptNotFound);

        // Submitted: nothing about the score or the questions until the window closes.
        var submitted = await SubmitAsync(student, attempt.Id);
        Assert.Equal(("Submitted", false, (int?)null, 0), (submitted.Status, submitted.ResultsReleased, submitted.CorrectCount, submitted.Questions.Count));
        await AssertProblemAsync(await SubmitRawAsync(student, attempt.Id), HttpStatusCode.Conflict, AssessmentErrorCodes.TestAttemptFinished);
        await AssertProblemAsync(await SaveRawAsync(student, attempt.Id, single.Position, []), HttpStatusCode.Conflict, AssessmentErrorCodes.TestAttemptFinished);
        await AssertProblemAsync(await StartRawAsync(student, open.Id), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestAttemptLimitReached);
        var during = (await ListAsync(student, subject)).Items.Single(row => row.Id == open.Id);
        Assert.Equal((1, (StudentTestResultSummary?)null, (Guid?)null), (during.AttemptsUsed, during.LastResult, during.InProgressAttemptId));
        // The database refuses a second attempt beyond the limit and changes to a finished attempt.
        Assert.Contains("within the test's attempt limit", _kit.DbError(
            $"""
            INSERT INTO assessment.test_attempts (id, test_id, student_id, class_id, attempt_number, status, question_count, started_at, deadline_at)
            VALUES ('{Guid.NewGuid()}', '{open.Id}', '{student.UserId}', '{Class6}', 2, 'InProgress', 2, now(), now() + interval '5 minutes')
            """), StringComparison.Ordinal);
        Assert.Contains("only once", _kit.DbError($"UPDATE assessment.test_attempts SET correct_count = 2 WHERE id = '{attempt.Id}'"), StringComparison.Ordinal);
        Assert.Contains("a graded answer is final", _kit.DbError($"UPDATE assessment.test_attempt_answers SET selected_option_ids = NULL WHERE attempt_id = '{attempt.Id}'"), StringComparison.Ordinal);

        // The window closes: the score, the grades, the key and the explanations are released.
        factory.Clock.Advance(TimeSpan.FromMinutes(10));
        var released = await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", student, language: _kit.DefaultLanguage));
        Assert.Equal(("Submitted", true, (int?)1), (released.Status, released.ResultsReleased, released.CorrectCount));
        Assert.False(released.Questions.Single(question => question.Position == single.Position).IsCorrect);
        Assert.True(released.Questions.Single(question => question.Position == multiple.Position).IsCorrect);
        Assert.All(released.Questions, question => Assert.StartsWith("Because", question.Explanation, StringComparison.Ordinal));
        var after = (await ListAsync(student, subject)).Items.Single(row => row.Id == open.Id);
        Assert.Equal(("Closed", true, 1, 2), (after.State, after.ResultsReleased, after.LastResult!.CorrectCount, after.LastResult.QuestionCount));
        await AssertProblemAsync(await StartRawAsync(student, open.Id), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestClosed);

        // Ids and counts only in the audit log, never answers.
        var audit = Api.Db.Column($"SELECT action || ' ' || coalesce(changes::text, '') FROM audit.audit_logs WHERE entity_type = 'test_attempt' AND entity_id = '{attempt.Id}' ORDER BY occurred_at, id");
        Assert.Equal(2, audit.Count);
        Assert.StartsWith("assessment.test_attempt_started", audit[0], StringComparison.Ordinal);
        Assert.StartsWith("assessment.test_attempt_submitted", audit[1], StringComparison.Ordinal);
        Assert.All(audit, line => Assert.DoesNotContain(wrong.ToString(), line, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Deadline_IsTheServerClock_NoGrace_ExpiredAttemptsFinishWithTheirSavedAnswers_AndTheWindowCapsIt()
    {
        var (author, reviewer, subject, questions) = await SetupAsync(Class6, 2);
        var test = await PreviewAsync(author, await PublishAsync(author, reviewer, subject, questions, duration: 2, closes: Now.AddMinutes(12), maxAttempts: 2));
        var student = await _kit.StudentAsync(Class6);

        var attempt = await StartAsync(student, test.Id);
        Assert.Equal(attempt.StartedAt.AddMinutes(2), attempt.DeadlineAt);
        var first = attempt.Questions[0];
        var key = Keys(questions);
        var right = first.Options.Where(option => key.Contains(option.Id)).Select(option => option.Id).ToList();
        await Save(student, attempt.Id, first.Position, right);

        // Exactly at the deadline: too late (no grace). The answer is not taken; the attempt finishes as Expired.
        factory.Clock.FreezeAt(attempt.DeadlineAt);
        await AssertProblemAsync(await SaveRawAsync(student, attempt.Id, attempt.Questions[1].Position, [attempt.Questions[1].Options[0].Id]),
            HttpStatusCode.Conflict, AssessmentErrorCodes.TestAttemptFinished);
        var expired = await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", student));
        Assert.Equal(("Expired", attempt.DeadlineAt, false), (expired.Status, expired.FinishedAt, expired.ResultsReleased));
        Assert.Equal("1", Api.Db.Single($"SELECT count(*) FROM assessment.test_attempt_answers WHERE attempt_id = '{attempt.Id}' AND selected_option_ids IS NULL"));
        Assert.Equal("1", Api.Db.Single($"SELECT correct_count FROM assessment.test_attempts WHERE id = '{attempt.Id}'"));

        // An attempt left past its deadline is finished by the next request (here: a new start, the second attempt), whose
        // deadline is capped by the window close.
        factory.Clock.Reset();
        var second = await StartAsync(student, test.Id);
        factory.Clock.Advance(TimeSpan.FromMinutes(3));
        var list = (await ListAsync(student, subject)).Items.Single();
        Assert.Equal((2, (Guid?)null), (list.AttemptsUsed, list.InProgressAttemptId));
        Assert.Equal("Expired", Api.Db.Single($"SELECT status FROM assessment.test_attempts WHERE id = '{second.Id}'"));
        Assert.Equal(["assessment.test_attempt_started", "assessment.test_attempt_expired"],
            Api.Db.Column($"SELECT action FROM audit.audit_logs WHERE entity_type = 'test_attempt' AND entity_id = '{second.Id}' ORDER BY occurred_at, id"));

        var capped = await PreviewAsync(author, await PublishAsync(author, reviewer, subject, questions, title: "Capped", duration: 60, closes: Now.AddMinutes(4)));
        var short1 = await StartAsync(student, capped.Id);
        Assert.Equal(capped.ClosesAt, short1.DeadlineAt);
        // The database recomputes the deadline: a wrong one is refused.
        var other = await _kit.StudentAsync(Class6);
        Assert.Contains("the deadline is the earlier", _kit.DbError(
            $"""
            INSERT INTO assessment.test_attempts (id, test_id, student_id, class_id, attempt_number, status, question_count, started_at, deadline_at)
            SELECT '{Guid.NewGuid()}', id, '{other.UserId}', class_id, 1, 'InProgress', 2, opens_at + interval '30 seconds', opens_at + interval '61 minutes'
            FROM assessment.tests WHERE id = '{capped.Id}'
            """), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Attempts_ConcurrentStartsMakeOne_ConcurrentSubmitsFinishOnce_AndATestWithAttemptsNeverReturnsToDraft()
    {
        var (author, reviewer, subject, questions) = await SetupAsync(Class6, 2);
        var test = await PreviewAsync(author, await PublishAsync(author, reviewer, subject, questions, maxAttempts: 3));
        var student = await _kit.StudentAsync(Class6);

        var starts = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => StartRawAsync(student, test.Id)));
        var ids = new List<Guid>();
        foreach (var response in starts)
        {
            ids.Add((await ReadAsync<StudentTestAttemptResponse>(response)).Id);
        }

        Assert.Single(ids.Distinct());
        Assert.Equal("1", Api.Db.Single($"SELECT count(*) FROM assessment.test_attempts WHERE test_id = '{test.Id}' AND student_id = '{student.UserId}'"));

        var submits = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SubmitRawAsync(student, ids[0])));
        Assert.Equal(1, submits.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.All(submits.Where(response => response.StatusCode != HttpStatusCode.OK), response => Assert.Equal(HttpStatusCode.Conflict, response.StatusCode));
        Assert.Equal(["assessment.test_attempt_started", "assessment.test_attempt_submitted"],
            Api.Db.Column($"SELECT action FROM audit.audit_logs WHERE entity_type = 'test_attempt' AND entity_id = '{ids[0]}' ORDER BY occurred_at, id"));

        var current = await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Get, $"{Tests}/{test.Id}", author));
        Assert.Equal(1, current.AttemptCount);
        await AssertProblemAsync(await ActionAsync(author, current, "unpublish"), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestHasAttempts);
        Assert.Contains("never returns to Draft", _kit.DbError(
            $"UPDATE assessment.tests SET status = 'Draft', is_preview = false, published_by = NULL WHERE id = '{test.Id}'"), StringComparison.Ordinal);
        Assert.Contains("only while the test is a Draft", _kit.DbError($"UPDATE assessment.test_questions SET version_id = NULL WHERE test_id = '{test.Id}'"), StringComparison.Ordinal);

        // Archived: an attempt in progress can no longer be continued; finished results stay readable.
        var running = await StartAsync(student, test.Id);
        await ActionAsync(author, current, "archive");
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{running.Id}", student), HttpStatusCode.NotFound, AssessmentErrorCodes.TestAttemptNotFound);
        Assert.Equal("Submitted", (await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{ids[0]}", student))).Status);
    }

    [Fact]
    public async Task ArchivedTest_InProgressAttempt_RefusedUntilItsDeadline_ThenFinishedOnceWithItsSavedAnswers_ResultsOnlyAfterTheWindow()
    {
        var (author, reviewer, subject, questions) = await SetupAsync(Class6, 2);
        var test = await PreviewAsync(author, await PublishAsync(author, reviewer, subject, questions, duration: 5, closes: Now.AddMinutes(10)));
        var student = await _kit.StudentAsync(Class6);
        var attempt = await StartWithOneRightAnswerAsync(student, test.Id, questions);
        Assert.Equal(HttpStatusCode.OK, (await ActionAsync(author, test, "archive")).StatusCode);

        // Before the deadline: no longer continued (no answer taken, no extra time), and nothing is discarded.
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", student), HttpStatusCode.NotFound, AssessmentErrorCodes.TestAttemptNotFound);
        await AssertProblemAsync(await SaveRawAsync(student, attempt.Id, attempt.Questions[1].Position, [attempt.Questions[1].Options[0].Id]),
            HttpStatusCode.NotFound, AssessmentErrorCodes.TestAttemptNotFound);
        await AssertProblemAsync(await SubmitRawAsync(student, attempt.Id), HttpStatusCode.NotFound, AssessmentErrorCodes.TestAttemptNotFound);
        Assert.Equal("InProgress", Api.Db.Single($"SELECT status FROM assessment.test_attempts WHERE id = '{attempt.Id}'"));
        Assert.Equal("1", Api.Db.Single($"SELECT count(*) FROM assessment.test_attempt_answers WHERE attempt_id = '{attempt.Id}' AND selected_option_ids IS NOT NULL"));

        // Past the deadline, concurrent reads finish it exactly once: Expired at its original deadline, graded from the
        // saved answers, and nothing about the questions or the score before the window closes.
        factory.Clock.Advance(TimeSpan.FromMinutes(6));
        var reads = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", student)));
        foreach (var response in reads)
        {
            var read = await ReadAsync<StudentTestAttemptResponse>(response);
            Assert.Equal(("Expired", (DateTimeOffset?)attempt.DeadlineAt, false, (int?)null), (read.Status, read.FinishedAt, read.ResultsReleased, read.CorrectCount));
            Assert.Empty(read.Questions);
        }

        AssertFinishedWithOneRightAnswer(attempt.Id);
        await AssertProblemAsync(await SaveRawAsync(student, attempt.Id, attempt.Questions[1].Position, [attempt.Questions[1].Options[0].Id]),
            HttpStatusCode.Conflict, AssessmentErrorCodes.TestAttemptFinished);
        await AssertProblemAsync(await SubmitRawAsync(student, attempt.Id), HttpStatusCode.Conflict, AssessmentErrorCodes.TestAttemptFinished);
        AssertFinishedWithOneRightAnswer(attempt.Id);

        // After the window closes: the result is released as for any finished attempt.
        factory.Clock.Advance(TimeSpan.FromMinutes(5));
        var released = await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", student));
        Assert.Equal(("Expired", true, (int?)1, 2), (released.Status, released.ResultsReleased, released.CorrectCount, released.Questions.Count));
        Assert.Single(released.Questions, question => question.IsCorrect == true);
    }

    [Fact]
    public async Task HiddenAnchor_InProgressAttempt_RefusedUntilItsDeadline_ThenReadAsFinishedWithItsSavedAnswers()
    {
        var (author, reviewer, subject, questions) = await SetupAsync(Class6, 2);
        var test = await PreviewAsync(author, await PublishAsync(author, reviewer, subject, questions, duration: 5, closes: Now.AddMinutes(10)));
        var student = await _kit.StudentAsync(Class6);
        var attempt = await StartWithOneRightAnswerAsync(student, test.Id, questions);
        Api.Db.Execute($"UPDATE academic.subjects SET status = 'Draft', published_at = NULL WHERE id = '{subject}'");

        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", student), HttpStatusCode.NotFound, AssessmentErrorCodes.TestAttemptNotFound);
        await AssertProblemAsync(await SubmitRawAsync(student, attempt.Id), HttpStatusCode.NotFound, AssessmentErrorCodes.TestAttemptNotFound);
        Assert.Equal("InProgress", Api.Db.Single($"SELECT status FROM assessment.test_attempts WHERE id = '{attempt.Id}'"));

        factory.Clock.Advance(TimeSpan.FromMinutes(6));
        // A late submit finishes it with the saved answers and is refused as finished (no answer taken after the deadline).
        await AssertProblemAsync(await SubmitRawAsync(student, attempt.Id), HttpStatusCode.Conflict, AssessmentErrorCodes.TestAttemptFinished);
        var finished = await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", student));
        Assert.Equal(("Expired", (DateTimeOffset?)attempt.DeadlineAt, false, (int?)null), (finished.Status, finished.FinishedAt, finished.ResultsReleased, finished.CorrectCount));
        Assert.Empty(finished.Questions);
        AssertFinishedWithOneRightAnswer(attempt.Id);
    }

    [Fact]
    public async Task RevokedClassAccess_AttemptStaysNotFound_ButIsFinishedAtItsDeadline_AndAnotherStudentNeverFinishesIt()
    {
        var (author, reviewer, subject, questions) = await SetupAsync(Class9, 2);
        var test = await PreviewAsync(author, await PublishAsync(author, reviewer, subject, questions, duration: 5, closes: Now.AddMinutes(10)));
        var student = await _kit.StudentAsync(Class6, Class9);
        var other = await _kit.StudentAsync(Class9);
        var attempt = await StartWithOneRightAnswerAsync(student, test.Id, questions);
        var swept = await StartWithOneRightAnswerAsync(student, (await PreviewAsync(author,
            await PublishAsync(author, reviewer, subject, questions, title: "Second", duration: 5, closes: Now.AddMinutes(10)))).Id, questions);
        TestClassAccess.Revoke(Api.Db, student.UserId, author.UserId, Class9);

        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", student), HttpStatusCode.NotFound, AssessmentErrorCodes.TestAttemptNotFound);
        factory.Clock.Advance(TimeSpan.FromMinutes(6));

        // Another Student's request never reaches the attempt, nor changes it.
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", other), HttpStatusCode.NotFound, AssessmentErrorCodes.TestAttemptNotFound);
        await AssertProblemAsync(await SubmitRawAsync(other, attempt.Id), HttpStatusCode.NotFound, AssessmentErrorCodes.TestAttemptNotFound);
        Assert.Equal("InProgress", Api.Db.Single($"SELECT status FROM assessment.test_attempts WHERE id = '{attempt.Id}'"));

        // The owner's request: still not found outside the approved classes, but the attempt is finished with its saved answers.
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", student), HttpStatusCode.NotFound, AssessmentErrorCodes.TestAttemptNotFound);
        AssertFinishedWithOneRightAnswer(attempt.Id);

        // Any list of the Student finishes the rest of their expired attempts, also of a class they no longer have.
        Assert.Equal("InProgress", Api.Db.Single($"SELECT status FROM assessment.test_attempts WHERE id = '{swept.Id}'"));
        await ListAsync(student, _kit.PublishedSubject(Class6));
        AssertFinishedWithOneRightAnswer(swept.Id);
    }

    [Fact]
    public async Task StudentList_FinishesExpiredAttemptsOfAnArchivedTest()
    {
        var (author, reviewer, subject, questions) = await SetupAsync(Class6, 2);
        var test = await PreviewAsync(author, await PublishAsync(author, reviewer, subject, questions, duration: 5, closes: Now.AddMinutes(10)));
        var student = await _kit.StudentAsync(Class6);
        var attempt = await StartWithOneRightAnswerAsync(student, test.Id, questions);
        Assert.Equal(HttpStatusCode.OK, (await ActionAsync(author, test, "archive")).StatusCode);

        await ListAsync(student, subject);
        Assert.Equal("InProgress", Api.Db.Single($"SELECT status FROM assessment.test_attempts WHERE id = '{attempt.Id}'"));
        factory.Clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Empty((await ListAsync(student, subject)).Items);
        AssertFinishedWithOneRightAnswer(attempt.Id);
    }

    /// <summary>Starts an attempt and saves the right answer to its first question only.</summary>
    private async Task<StudentTestAttemptResponse> StartWithOneRightAnswerAsync(TestSessions.SignedIn student, Guid testId, IEnumerable<ContentItemDetailResponse> questions)
    {
        var attempt = await StartAsync(student, testId);
        var key = Keys(questions);
        var first = attempt.Questions[0];
        await Save(student, attempt.Id, first.Position, first.Options.Where(option => key.Contains(option.Id)).Select(option => option.Id).ToList());
        return attempt;
    }

    /// <summary>Expired at its deadline, the saved answer kept and graded (1 of 2 right), audited once as started then expired.</summary>
    private void AssertFinishedWithOneRightAnswer(Guid attemptId)
    {
        Assert.Equal("Expired|true|1", Api.Db.Single(
            $"SELECT status || '|' || (finished_at = deadline_at) || '|' || correct_count FROM assessment.test_attempts WHERE id = '{attemptId}'"));
        Assert.Equal("1|1", Api.Db.Single(
            $"SELECT count(*) FILTER (WHERE selected_option_ids IS NOT NULL) || '|' || count(*) FILTER (WHERE is_correct) FROM assessment.test_attempt_answers WHERE attempt_id = '{attemptId}'"));
        Assert.Equal(["assessment.test_attempt_started", "assessment.test_attempt_expired"],
            Api.Db.Column($"SELECT action FROM audit.audit_logs WHERE entity_type = 'test_attempt' AND entity_id = '{attemptId}' ORDER BY occurred_at, id"));
    }

    [Fact]
    public async Task PinnedVersions_AreNeverReplaced_ACorrectedQuestionBlocksNewStarts_ExistingAttemptsKeepTheirVersion()
    {
        var (author, reviewer, subject, questions) = await SetupAsync(Class6, 1);
        var test = await PreviewAsync(author, await PublishAsync(author, reviewer, subject, questions, maxAttempts: 2));
        var pinned = test.Questions.Single().VersionId!.Value;
        var student = await _kit.StudentAsync(Class6);
        var attempt = await StartAsync(student, test.Id);

        // A correction publishes version 2: the test keeps version 1; the running attempt keeps it too; a new start is refused.
        await CorrectAsync(author, reviewer, questions[0]);
        var after = await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Get, $"{Tests}/{test.Id}", author));
        Assert.Equal(pinned, after.Questions.Single().VersionId);
        Assert.NotEqual(pinned, after.Questions.Single().PublishedVersionId);
        Assert.Equal(pinned, Guid.Parse(Api.Db.Single($"SELECT version_id FROM assessment.test_attempt_answers WHERE attempt_id = '{attempt.Id}'")));
        await SubmitAsync(student, attempt.Id);
        await AssertProblemAsync(await StartRawAsync(student, test.Id), HttpStatusCode.Conflict, AssessmentErrorCodes.TestQuestionsChanged);
        Assert.Contains("only the selection and the grade change", _kit.DbError(
            $"UPDATE assessment.test_attempt_answers SET version_id = '{after.Questions.Single().PublishedVersionId}' WHERE attempt_id = '{attempt.Id}'"),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Permissions_ExamManageWrites_PreviewNeedsContentPreview_ReadsNeedEither_ClassScope()
    {
        var (author, reviewer, subject, questions) = await SetupAsync(Class6, 1);
        var test = await PublishAsync(author, reviewer, subject, questions);

        _kit.ResetPermissions();
        _kit.GrantAcademicAdmin(Permissions.ContentPreview);
        Assert.Equal(test.Id, (await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Get, $"{Tests}/{test.Id}", author))).Id);
        await AssertProblemAsync(await CreateRawAsync(author, subject, "No", [questions[0].Item.Id]), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await ReserveRawAsync(author, questions[0].Item.Id, false), HttpStatusCode.Forbidden, "auth.forbidden");
        Assert.True((await PreviewAsync(author, test)).IsPreview);

        _kit.ResetPermissions();
        _kit.GrantAcademicAdmin(Permissions.ExamManage);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{Tests}/{test.Id}/preview", author, new SetTestPreviewRequest(false, test.Version)),
            HttpStatusCode.Forbidden, "auth.forbidden");
        var outsider = await _kit.AdminAsync(Class9);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Tests}/{test.Id}", outsider), HttpStatusCode.NotFound, AssessmentErrorCodes.TestNotFound);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Tests}?anchorKind=Subject&anchorId={subject}", outsider), HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);

        _kit.ResetPermissions();
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Tests}/{test.Id}", author), HttpStatusCode.Forbidden, "auth.forbidden");
        var student = await _kit.StudentAsync(Class6);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Tests}/{test.Id}", student), HttpStatusCode.Forbidden, "auth.forbidden");
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>
    /// Two exam managers (who also author and review content), a published subject and <paramref name="count"/> published
    /// questions on it (reserved unless <paramref name="reserve"/> is false).
    /// </summary>
    private async Task<(TestSessions.SignedIn Author, TestSessions.SignedIn Reviewer, Guid Subject, ContentItemDetailResponse[] Questions)> SetupAsync(
        Guid classId, int count, bool reserve = true, int[][]? correct = null)
    {
        factory.Clock.Reset();
        var (author, reviewer) = await _kit.TwoAdminsAsync(classId);
        _kit.GrantAcademicAdmin(Permissions.ExamManage);
        var subject = _kit.PublishedSubject(classId);
        var questions = new ContentItemDetailResponse[count];
        for (var index = 0; index < count; index++)
        {
            var key = correct?[index] ?? [0];
            questions[index] = await _kit.PublishAsync(author, reviewer,
                await _kit.CreateQuestionAsync(author, "Subject", subject, $"Test question {index} {Guid.NewGuid()}", correct: key, optionCount: 3));
        }

        if (reserve)
        {
            await ReserveAllAsync(author, questions);
        }

        return (author, reviewer, subject, questions);
    }

    private async Task ReserveAllAsync(TestSessions.SignedIn caller, IEnumerable<ContentItemDetailResponse> questions)
    {
        foreach (var question in questions)
        {
            await Reserve(caller, question.Item.Id, true);
        }
    }

    private Task<HttpResponseMessage> ReserveRawAsync(TestSessions.SignedIn caller, Guid itemId, bool reserved) =>
        Api.SendAsync(HttpMethod.Put, $"{Tests}/question-reservations/{itemId}", caller, new SetQuestionReservationRequest(reserved));

    private async Task<QuestionReservationResponse> Reserve(TestSessions.SignedIn caller, Guid itemId, bool reserved) =>
        await ReadAsync<QuestionReservationResponse>(await ReserveRawAsync(caller, itemId, reserved));

    private Task<HttpResponseMessage> CreateRawAsync(
        TestSessions.SignedIn caller, Guid subject, string title, IReadOnlyList<Guid> items,
        int duration = 5, DateTimeOffset? opens = null, DateTimeOffset? closes = null, int maxAttempts = 1) =>
        Api.SendAsync(HttpMethod.Post, Tests, caller, new CreateTestRequest(
            "Subject", subject, [new(_kit.DefaultLanguage, title, null)], duration, opens ?? Now.AddMinutes(-1), closes ?? Now.AddMinutes(10), maxAttempts, items.ToList()));

    private async Task<TestResponse> CreateAsync(
        TestSessions.SignedIn caller, Guid subject, string title, IReadOnlyList<ContentItemDetailResponse> questions,
        int duration = 5, DateTimeOffset? opens = null, DateTimeOffset? closes = null, int maxAttempts = 1) =>
        await ReadAsync<TestResponse>(await CreateRawAsync(caller, subject, title, questions.Select(question => question.Item.Id).ToList(), duration, opens, closes, maxAttempts),
            HttpStatusCode.Created);

    private Task<HttpResponseMessage> UpdateRawAsync(TestSessions.SignedIn caller, TestResponse test, string title, IReadOnlyList<ContentItemDetailResponse> questions) =>
        Api.SendAsync(HttpMethod.Put, $"{Tests}/{test.Id}", caller, new UpdateTestRequest(
            test.Version, [new(_kit.DefaultLanguage, title, null)], test.DurationMinutes, test.OpensAt, test.ClosesAt, test.MaxAttempts,
            questions.Select(question => question.Item.Id).ToList()));

    /// <summary>Created by the author, published by the reviewer (reviewer ≠ author).</summary>
    private async Task<TestResponse> PublishAsync(
        TestSessions.SignedIn author, TestSessions.SignedIn reviewer, Guid subject, IReadOnlyList<ContentItemDetailResponse> questions,
        string title = "Test", int duration = 5, DateTimeOffset? opens = null, DateTimeOffset? closes = null, int maxAttempts = 1) =>
        await ReadAsync<TestResponse>(await ActionAsync(reviewer, await CreateAsync(author, subject, title, questions, duration, opens, closes, maxAttempts), "publish"));

    private async Task<TestResponse> PreviewAsync(TestSessions.SignedIn caller, TestResponse test) =>
        await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Put, $"{Tests}/{test.Id}/preview", caller, new SetTestPreviewRequest(true, test.Version)));

    private Task<HttpResponseMessage> ActionAsync(TestSessions.SignedIn caller, TestResponse test, string action) =>
        Api.SendAsync(HttpMethod.Post, $"{Tests}/{test.Id}/{action}", caller, new TestActionRequest(test.Version));

    private async Task<PagedResponse<StudentTestResponse>> ListAsync(TestSessions.SignedIn student, Guid subject) =>
        await ReadAsync<PagedResponse<StudentTestResponse>>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/tests?anchorKind=Subject&anchorId={subject}", student));

    private Task<HttpResponseMessage> StartRawAsync(TestSessions.SignedIn student, Guid testId) =>
        Api.SendAsync(HttpMethod.Post, $"{Mine}/tests/{testId}/attempts", student, language: _kit.DefaultLanguage);

    private async Task<StudentTestAttemptResponse> StartAsync(TestSessions.SignedIn student, Guid testId) =>
        await ReadAsync<StudentTestAttemptResponse>(await StartRawAsync(student, testId));

    private Task<HttpResponseMessage> SaveRawAsync(TestSessions.SignedIn student, Guid attemptId, int position, List<Guid> options) =>
        Api.SendAsync(HttpMethod.Put, $"{Mine}/test-attempts/{attemptId}/answers/{position}", student, new SaveTestAnswerRequest(options));

    private async Task<StudentTestAttemptResponse> Save(TestSessions.SignedIn student, Guid attemptId, int position, List<Guid> options) =>
        await ReadAsync<StudentTestAttemptResponse>(await SaveRawAsync(student, attemptId, position, options));

    private Task<HttpResponseMessage> SubmitRawAsync(TestSessions.SignedIn student, Guid attemptId) =>
        Api.SendAsync(HttpMethod.Post, $"{Mine}/test-attempts/{attemptId}/submit", student, language: _kit.DefaultLanguage);

    private async Task<StudentTestAttemptResponse> SubmitAsync(TestSessions.SignedIn student, Guid attemptId) =>
        await ReadAsync<StudentTestAttemptResponse>(await SubmitRawAsync(student, attemptId));

    private static T Json<T>(string body) =>
        System.Text.Json.JsonSerializer.Deserialize<T>(body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;

    /// <summary>The correct option ids of the questions' versions.</summary>
    private static HashSet<Guid> Keys(IEnumerable<ContentItemDetailResponse> questions) =>
        questions.SelectMany(question => question.Versions.SelectMany(version => version.Question?.Options ?? []))
            .Where(option => option.IsCorrect).Select(option => option.Id).ToHashSet();

    /// <summary>A new version of the question with option 1 as the key, published.</summary>
    private async Task CorrectAsync(TestSessions.SignedIn author, TestSessions.SignedIn reviewer, ContentItemDetailResponse question)
    {
        var current = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Get, $"/api/v1/content/items/{question.Item.Id}", author));
        var copied = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, $"/api/v1/content/items/{question.Item.Id}/versions", author,
            new CreateContentVersionRequest(AssessmentTestKit.Version(current, 1).Id, current.Item.Version)), HttpStatusCode.Created);
        var v2 = AssessmentTestKit.Version(copied, 2);
        var saved = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Put, $"/api/v1/content/questions/{question.Item.Id}/versions/{v2.Id}", author,
            _kit.SaveRequest(v2.Version, current.Item.Title!, correct: [1], optionCount: 3)));
        await _kit.ActAsync(reviewer, await _kit.ActAsync(author, saved, null, "submit", 2), null, "approve-and-publish", 2);
    }
}

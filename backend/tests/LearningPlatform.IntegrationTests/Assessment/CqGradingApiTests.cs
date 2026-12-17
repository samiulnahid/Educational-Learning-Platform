using System.Net;
using LearningPlatform.Application.Assessment;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Assessment;

/// <summary>
/// L6.3 CQ answering and manual grading in timed tests (L6-D12, L6-D13, L6-D16..L6-D20) through the real API against a
/// DISPOSABLE database: typed answers per sub-question with autosave and limits, one assigned grader per attempt (blind,
/// never the CQ's author, class-scoped), whole marks with an optional comment, grades editable until an explicit release
/// that needs the window closed and every CQ answer graded, then immutable; model answers only after release and marking
/// guides never for Students; MCQ and CQ results reported separately; MCQ-only tests unchanged; the database guards.
/// </summary>
public sealed class CqGradingApiTests(TimedTestApiFactory factory) : IClassFixture<TimedTestApiFactory>, IDisposable
{
    private const string Tests = "/api/v1/tests";
    private const string Grading = "/api/v1/grading/attempts";
    private const string Mine = "/api/v1/me";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AssessmentTestKit _kit = new(factory);

    private AcademicTestClient Api => _kit.Api;

    private DateTimeOffset Now => factory.Clock.GetUtcNow();

    public void Dispose() => factory.Clock.Reset();

    [Fact]
    public async Task CqTest_AnswerAutosaveGradeRelease_PrivateUntilRelease_GuidesNever_ResultsSeparate_Audited()
    {
        var setup = await SetupAsync();
        var test = await PublishTestAsync(setup, [setup.Mcq, setup.Cq]);
        Assert.Equal((true, (DateTimeOffset?)null), (test.HasCqQuestions, test.ResultsReleasedAt));
        Assert.Equal(["CqQuestion", "McqQuestion"], test.Questions.Select(question => question.ContentType).Order());
        var student = await StudentAsync(Class6);

        // Start: the CQ's prompts, no model answer, no marking guide, no grade.
        using var started = await Api.SendAsync(HttpMethod.Post, $"{Mine}/tests/{test.Id}/attempts", student, language: _kit.DefaultLanguage);
        var startedBody = await started.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        AssertNoSecrets(startedBody, answers: true);
        var attempt = Json<StudentTestAttemptResponse>(startedBody);
        Assert.Equal((true, 1, (int?)null, (int?)5), (attempt.HasCqQuestions, attempt.McqQuestionCount, attempt.CqMarks, attempt.CqMaxMarks));
        var cq = attempt.Questions.Single(question => question.ContentType == "CqQuestion");
        var mcq = attempt.Questions.Single(question => question.ContentType == "McqQuestion");
        Assert.Equal([(1, 3), (2, 2)], cq.CqParts!.Select(part => (part.Position, part.MaxMarks)));
        Assert.All(cq.CqParts!, part => Assert.Equal(((string?)null, (int?)null, (string?)null), (part.Answer, part.Marks, part.ModelAnswer)));
        var (part1, part2) = (cq.CqParts![0].PartId, cq.CqParts[1].PartId);

        // Autosave: trimmed, NFC, recoverable on resume; empty clears; limits and positions checked.
        await SaveCqAsync(student, attempt.Id, cq.Position, part1, "  First draft  ");
        var saved = await SaveCqAsync(student, attempt.Id, cq.Position, part1, "MY-ANSWER one");
        await SaveCqAsync(student, attempt.Id, cq.Position, part2, "MY-ANSWER two");
        Assert.Equal(["MY-ANSWER one", null], saved.Questions.Single(question => question.Position == cq.Position).CqParts!.Select(part => part.Answer));
        var cleared = await SaveCqAsync(student, attempt.Id, cq.Position, part2, "   ");
        Assert.Null(cleared.Questions.Single(question => question.Position == cq.Position).CqParts![1].Answer);
        await SaveCqAsync(student, attempt.Id, cq.Position, part2, new string('x', 4990) + "é");
        await AssertProblemAsync(await SaveCqRawAsync(student, attempt.Id, cq.Position, part2, new string('x', 5001)),
            HttpStatusCode.BadRequest, AssessmentErrorCodes.TestAttemptInvalidCqAnswer);
        await AssertProblemAsync(await SaveCqRawAsync(student, attempt.Id, mcq.Position, part1, "wrong question"),
            HttpStatusCode.BadRequest, AssessmentErrorCodes.TestAttemptInvalidCqAnswer);
        await AssertProblemAsync(await SaveCqRawAsync(student, attempt.Id, cq.Position, Guid.NewGuid(), "unknown part"),
            HttpStatusCode.BadRequest, AssessmentErrorCodes.TestAttemptInvalidCqAnswer);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{Mine}/test-attempts/{attempt.Id}/answers/{cq.Position}", student, new SaveTestAnswerRequest([])),
            HttpStatusCode.BadRequest, AssessmentErrorCodes.TestAttemptInvalidAnswer);
        var resumed = await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", student));
        var resumedParts = resumed.Questions.Single(question => question.Position == cq.Position).CqParts!;
        Assert.Equal(("MY-ANSWER one", 4991), (resumedParts[0].Answer, resumedParts[1].Answer!.Length));
        Assert.EndsWith("é", resumedParts[1].Answer, StringComparison.Ordinal);
        await SaveCqAsync(student, attempt.Id, cq.Position, part2, "MY-ANSWER two");
        await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Put, $"{Mine}/test-attempts/{attempt.Id}/answers/{mcq.Position}", student,
            new SaveTestAnswerRequest([setup.McqKey])));

        // Nothing is graded while the attempt runs; finishing keeps the CQ ungraded (only the MCQ is marked).
        await AssertProblemAsync(await ClaimRawAsync(setup.Grader, attempt.Id), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.GradingAttemptNotFinished);
        var submitted = await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/test-attempts/{attempt.Id}/submit", student, language: _kit.DefaultLanguage));
        Assert.Equal(("Submitted", false, (int?)null), (submitted.Status, submitted.ResultsReleased, submitted.CorrectCount));
        await AssertProblemAsync(await SaveCqRawAsync(student, attempt.Id, cq.Position, part1, "late"), HttpStatusCode.Conflict, AssessmentErrorCodes.TestAttemptFinished);

        // The queue: blind, nothing to release yet (the window is open).
        using var queueResponse = await Api.SendAsync(HttpMethod.Get, $"{Tests}/{test.Id}/grading", setup.Grader);
        var queueBody = await queueResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, queueResponse.StatusCode);
        Assert.DoesNotContain(student.UserId.ToString(), queueBody, StringComparison.OrdinalIgnoreCase);
        var queue = Json<TestGradingResponse>(queueBody);
        Assert.Equal((1, 2, false), (queue.AttemptCount, queue.UngradedPartCount, queue.CanRelease));
        Assert.Equal((false, 2, 0, 5), (queue.Attempts[0].IsAssigned, queue.Attempts[0].PartCount, queue.Attempts[0].GradedCount, queue.Attempts[0].MaxMarks));

        // Assignment: never the CQ's author; the attempt is visible only to its grader; one grader at a time.
        await AssertProblemAsync(await ClaimRawAsync(setup.Author, attempt.Id), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.GradingOwnCq);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Grading}/{attempt.Id}", setup.Grader), HttpStatusCode.Forbidden, AssessmentErrorCodes.GradingNotAssigned);
        using var claimed = await ClaimRawAsync(setup.Grader, attempt.Id);
        var claimedBody = await claimed.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, claimed.StatusCode);
        Assert.DoesNotContain(student.UserId.ToString(), claimedBody, StringComparison.OrdinalIgnoreCase);
        var grading = Json<GradingAttemptResponse>(claimedBody);
        var gradingParts = grading.Questions.Single().Parts;
        Assert.Equal(["MY-ANSWER one", "MY-ANSWER two"], gradingParts.Select(part => part.Answer));
        Assert.Equal("SECRET-ANSWER 0", gradingParts[0].ModelAnswers.Single().Text);
        Assert.Equal("SECRET-GUIDE 0", gradingParts[0].MarkingGuides.Single().Text);
        Assert.Equal((0, 5), (grading.Marks, grading.MaxMarks));
        await ReadAsync<GradingAttemptResponse>(await ClaimRawAsync(setup.Grader, attempt.Id));
        await AssertProblemAsync(await ClaimRawAsync(setup.OtherGrader, attempt.Id), HttpStatusCode.Conflict, AssessmentErrorCodes.GradingAlreadyAssigned);
        await AssertProblemAsync(await GradeRawAsync(setup.OtherGrader, attempt.Id, part1, 1, null), HttpStatusCode.Forbidden, AssessmentErrorCodes.GradingNotAssigned);

        // Grades: whole marks within the part's maximum; a comment of at most 2,000 characters; regrading until release.
        await AssertProblemAsync(await GradeRawAsync(setup.Grader, attempt.Id, part1, 4, null), HttpStatusCode.BadRequest, AssessmentErrorCodes.GradingInvalidGrade);
        await AssertProblemAsync(await GradeRawAsync(setup.Grader, attempt.Id, part1, -1, null), HttpStatusCode.BadRequest, AssessmentErrorCodes.GradingInvalidGrade);
        await AssertProblemAsync(await GradeRawAsync(setup.Grader, attempt.Id, part1, 1, new string('c', 2001)), HttpStatusCode.BadRequest, AssessmentErrorCodes.GradingInvalidGrade);
        using (var fractional = await Api.SendRawAsync(HttpMethod.Put, $"{Grading}/{attempt.Id}/parts/{part1}", setup.Grader, """{"marks":1.5}"""))
        {
            Assert.Equal(HttpStatusCode.BadRequest, fractional.StatusCode);
        }

        await GradeAsync(setup.Grader, attempt.Id, part1, 1, null);
        await GradeAsync(setup.Grader, attempt.Id, part1, 3, "GRADER-COMMENT well argued");
        var graded = await GradeAsync(setup.Grader, attempt.Id, part2, 1, null);
        Assert.Equal((4, 5), (graded.Marks, graded.MaxMarks));

        // Graded but not released: the Student sees no marks, comments or model answers, and the release waits for the close.
        var unreleased = await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", student);
        var unreleasedBody = await unreleased.Content.ReadAsStringAsync();
        AssertNoSecrets(unreleasedBody, answers: true);
        Assert.DoesNotContain("GRADER-COMMENT", unreleasedBody, StringComparison.Ordinal);
        Assert.Null(Json<StudentTestAttemptResponse>(unreleasedBody).CqMarks);
        await AssertProblemAsync(await ReleaseRawAsync(setup.Reviewer, test), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestReleaseWindowOpen);

        // L6-D17: the closed window alone releases nothing for a test with CQs.
        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        var closedList = await ReadAsync<PagedResponse<StudentTestResponse>>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/tests?anchorKind=Subject&anchorId={setup.Subject}", student));
        Assert.Equal((false, true), (closedList.Items.Single().ResultsReleased, closedList.Items.Single().HasCqQuestions));
        var closedAttempt = await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", student);
        AssertNoSecrets(await closedAttempt.Content.ReadAsStringAsync(), answers: true);
        Assert.True((await ReadAsync<TestGradingResponse>(await Api.SendAsync(HttpMethod.Get, $"{Tests}/{test.Id}/grading", setup.Reviewer))).CanRelease);

        var released = await ReadAsync<TestResponse>(await ReleaseRawAsync(setup.Reviewer, test));
        Assert.NotNull(released.ResultsReleasedAt);
        await AssertProblemAsync(await ReleaseRawAsync(setup.Reviewer, released), HttpStatusCode.Conflict, AssessmentErrorCodes.TestAlreadyReleased);

        // Final: no regrade, no reassignment, and the database refuses either way.
        await AssertProblemAsync(await GradeRawAsync(setup.Grader, attempt.Id, part2, 2, null), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.GradingReleased);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Post, $"{Grading}/{attempt.Id}/unassign", setup.Grader), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.GradingReleased);
        Assert.Contains("grades are final once the results are released", _kit.DbError(
            $"UPDATE assessment.test_attempt_cq_parts SET marks = 0, graded_at = now() WHERE attempt_id = '{attempt.Id}' AND part_id = '{part2}'"), StringComparison.Ordinal);
        Assert.Contains("is not allowed", _kit.DbError($"DELETE FROM assessment.test_result_releases WHERE test_id = '{test.Id}'"), StringComparison.Ordinal);

        // Released: MCQ and CQ results separately, the comment and the model answer; marking guides never.
        using var resultResponse = await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{attempt.Id}", student);
        var resultBody = await resultResponse.Content.ReadAsStringAsync();
        AssertNoSecrets(resultBody, answers: false);
        var result = Json<StudentTestAttemptResponse>(resultBody);
        Assert.Equal((true, (int?)1, 1, (int?)4, (int?)5), (result.ResultsReleased, result.CorrectCount, result.McqQuestionCount, result.CqMarks, result.CqMaxMarks));
        var resultParts = result.Questions.Single(question => question.ContentType == "CqQuestion").CqParts!;
        Assert.Equal([(3, "GRADER-COMMENT well argued", "SECRET-ANSWER 0"), (1, null, "SECRET-ANSWER 1")],
            resultParts.Select(part => (part.Marks!.Value, part.Comment, part.ModelAnswer!)));
        var list = await ReadAsync<PagedResponse<StudentTestResponse>>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/tests?anchorKind=Subject&anchorId={setup.Subject}", student));
        Assert.Equal((true, 1, (int?)4, (int?)5), (list.Items.Single().ResultsReleased, list.Items.Single().LastResult!.McqQuestionCount, list.Items.Single().LastResult!.CqMarks, list.Items.Single().LastResult!.CqMaxMarks));

        // Audited, without answer or comment text.
        Assert.Equal(
            ["assessment.test_attempt_grader_assigned", "assessment.cq_part_graded", "assessment.cq_part_graded", "assessment.cq_part_graded"],
            Api.Db.Column($"SELECT action FROM audit.audit_logs WHERE entity_type = 'test_attempt' AND entity_id = '{attempt.Id}' AND action LIKE 'assessment.%grade%' ORDER BY occurred_at, id"));
        Assert.Equal(["1|null|1|false", "1|1|3|true", "2|null|1|false"], Api.Db.Column(
            $"SELECT (changes ->> 'partPosition') || '|' || coalesce(changes ->> 'previousMarks', 'null') || '|' || (changes ->> 'marks') || '|' || (changes ->> 'hasComment') FROM audit.audit_logs WHERE entity_id = '{attempt.Id}' AND action = 'assessment.cq_part_graded' ORDER BY occurred_at, id"));
        Assert.Equal(["1"], Api.Db.Column($"SELECT count(*)::text FROM audit.audit_logs WHERE entity_id = '{test.Id}' AND action = 'assessment.test_results_released'"));
        Assert.Equal(["0"], Api.Db.Column(
            "SELECT count(*)::text FROM audit.audit_logs WHERE coalesce(changes::text, '') || coalesce(metadata::text, '') ~ '(MY-ANSWER|GRADER-COMMENT|SECRET-)'"));
    }

    [Fact]
    public async Task Release_NeedsEveryCqGraded_AndNoAttemptInProgress_McqOnlyTestsKeepTheirReleaseAtClose()
    {
        var setup = await SetupAsync();
        var cqTest = await PublishTestAsync(setup, [setup.Cq]);
        var mcqTest = await PublishTestAsync(setup, [setup.Mcq]);
        var student = await StudentAsync(Class6);
        var running = await StartAsync(student, cqTest.Id);
        var mcqAttempt = await StartAsync(student, mcqTest.Id);
        await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Put, $"{Mine}/test-attempts/{mcqAttempt.Id}/answers/1", student,
            new SaveTestAnswerRequest([setup.McqKey])));

        factory.Clock.Advance(TimeSpan.FromMinutes(11));

        // L6-D20: an MCQ-only test is released at its close, as in L6.1, and needs no explicit release.
        var mcqResult = await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{mcqAttempt.Id}", student));
        Assert.Equal((true, (int?)1, false, (int?)null), (mcqResult.ResultsReleased, mcqResult.CorrectCount, mcqResult.HasCqQuestions, mcqResult.CqMaxMarks));
        await AssertProblemAsync(await ReleaseRawAsync(setup.Reviewer, mcqTest), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestReleaseNotNeeded);

        // The expired attempt is finished first (lazily); its CQ is ungraded (an unanswered part still needs its grade).
        await AssertProblemAsync(await ReleaseRawAsync(setup.Reviewer, cqTest), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.TestReleaseUngraded);
        Assert.Equal(["Expired"], Api.Db.Column($"SELECT status FROM assessment.test_attempts WHERE id = '{running.Id}'"));
        Assert.Contains("results are released when every CQ answer is graded", _kit.DbError(
            $"INSERT INTO assessment.test_result_releases (test_id, released_by, released_at) VALUES ('{cqTest.Id}', '{setup.Reviewer.UserId}', now() + interval '1 day')"), StringComparison.Ordinal);
        var queue = await ReadAsync<TestGradingResponse>(await Api.SendAsync(HttpMethod.Get, $"{Tests}/{cqTest.Id}/grading", setup.Grader));
        Assert.Equal((2, false), (queue.UngradedPartCount, queue.CanRelease));

        await ReadAsync<GradingAttemptResponse>(await ClaimRawAsync(setup.Grader, running.Id));
        var grading = await ReadAsync<GradingAttemptResponse>(await Api.SendAsync(HttpMethod.Get, $"{Grading}/{running.Id}", setup.Grader));
        Assert.All(grading.Questions.Single().Parts, part => Assert.Null(part.Answer));
        foreach (var part in grading.Questions.Single().Parts)
        {
            await GradeAsync(setup.Grader, running.Id, part.PartId, 0, null);
        }

        // Unassigning keeps the grades; release needs exam.manage.
        var afterUnassign = await ReadAsync<TestGradingResponse>(await Api.SendAsync(HttpMethod.Post, $"{Grading}/{running.Id}/unassign", setup.Grader));
        Assert.Equal((false, 2, true), (afterUnassign.Attempts.Single().IsAssigned, afterUnassign.Attempts.Single().GradedCount, afterUnassign.CanRelease));
        var released = await ReadAsync<TestResponse>(await ReleaseRawAsync(setup.Reviewer, cqTest));
        Assert.NotNull(released.ResultsReleasedAt);
        var result = await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/test-attempts/{running.Id}", student));
        Assert.Equal((true, 0, (int?)0, (int?)5, (int?)0), (result.ResultsReleased, result.McqQuestionCount, result.CqMarks, result.CqMaxMarks, result.CorrectCount));
        await AssertProblemAsync(await ClaimRawAsync(setup.Grader, running.Id), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.GradingReleased);
    }

    [Fact]
    public async Task Regrade_RacingARelease_WaitsForItOnTheTestRow_ThenIsRefusedWith422_AndTheGradeStays()
    {
        var setup = await SetupAsync();
        var test = await PublishTestAsync(setup, [setup.Cq]);
        var student = await StudentAsync(Class6);
        var attempt = await StartAsync(student, test.Id);
        factory.Clock.Advance(TimeSpan.FromMinutes(11));
        await ReadAsync<TestGradingResponse>(await Api.SendAsync(HttpMethod.Get, $"{Tests}/{test.Id}/grading", setup.Grader)); // finishes the attempt
        await ReadAsync<GradingAttemptResponse>(await ClaimRawAsync(setup.Grader, attempt.Id));
        var parts = (await ReadAsync<GradingAttemptResponse>(await Api.SendAsync(HttpMethod.Get, $"{Grading}/{attempt.Id}", setup.Grader))).Questions.Single().Parts;
        foreach (var part in parts)
        {
            await GradeAsync(setup.Grader, attempt.Id, part.PartId, 1, null);
        }

        // A release holds the test row (its trigger locks it FOR UPDATE) and has not committed yet.
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var release = await connection.BeginTransactionAsync();
        await using (var insert = new NpgsqlCommand(
            $"INSERT INTO assessment.test_result_releases (test_id, released_by, released_at) VALUES ('{test.Id}', '{setup.Reviewer.UserId}', now() + interval '1 day')",
            connection, release))
        {
            await insert.ExecuteNonQueryAsync();
        }

        // A regrade waits for it on the test row before checking the release (not inside the database's own guard), so once
        // the release commits it is refused as released (422), not as a failed write, and the grade stays.
        var regrade = GradeRawAsync(setup.Grader, attempt.Id, parts[0].PartId, 2, "late change");
        await Api.WaitForLockWaiterAsync("assessment.test", TimeSpan.FromSeconds(15)); // the regrade, blocked on the test row
        await release.CommitAsync();
        await AssertProblemAsync(await regrade, HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.GradingReleased);
        Assert.Equal([("1", "")], Api.Db.Rows($"SELECT marks::text, coalesce(comment, '') FROM assessment.test_attempt_cq_parts WHERE part_id = '{parts[0].PartId}'")
            .Select(row => (row[0], row[1])));
    }

    [Fact]
    public async Task Grading_IsClassScoped_NeedsExamGrade_RefusesStudents_AndTheDatabaseGuardsEveryRule()
    {
        var setup = await SetupAsync();
        var test = await PublishTestAsync(setup, [setup.Cq]);
        var student = await StudentAsync(Class6);
        var attempt = await StartAsync(student, test.Id);
        var partId = attempt.Questions.Single().CqParts![0].PartId;

        // An attempt runs: parts cannot be graded or added; answers never change once finished.
        Assert.Contains("a part is graded only once its attempt has finished", _kit.DbError(
            $"UPDATE assessment.test_attempt_cq_parts SET marks = 1, graded_by = '{setup.Grader.UserId}', graded_at = now() WHERE attempt_id = '{attempt.Id}' AND part_id = '{partId}'"),
            StringComparison.Ordinal);
        Assert.Contains("a grader is assigned to a finished attempt with CQs", _kit.DbError(
            $"INSERT INTO assessment.test_attempt_graders (attempt_id, grader_id, changed_at) VALUES ('{attempt.Id}', '{setup.Grader.UserId}', now())"), StringComparison.Ordinal);
        await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/test-attempts/{attempt.Id}/submit", student, language: _kit.DefaultLanguage));
        Assert.Contains("an answer changes only while the attempt is InProgress", _kit.DbError(
            $"UPDATE assessment.test_attempt_cq_parts SET answer_text = 'late', answered_at = now() WHERE attempt_id = '{attempt.Id}' AND part_id = '{partId}'"), StringComparison.Ordinal);
        Assert.Contains("parts are added to an InProgress attempt", _kit.DbError(
            $"INSERT INTO assessment.test_attempt_cq_parts (attempt_id, position, part_id, version_id, part_position, max_marks) SELECT attempt_id, position, part_id, version_id, part_position, max_marks FROM assessment.test_attempt_cq_parts WHERE attempt_id = '{attempt.Id}' LIMIT 1"),
            StringComparison.Ordinal);
        Assert.Contains("is not allowed", _kit.DbError($"DELETE FROM assessment.test_attempt_cq_parts WHERE attempt_id = '{attempt.Id}'"), StringComparison.Ordinal);
        Assert.Contains("the author of a CQ of the attempt never grades it", _kit.DbError(
            $"INSERT INTO assessment.test_attempt_graders (attempt_id, grader_id, changed_at) VALUES ('{attempt.Id}', '{setup.Author.UserId}', now())"), StringComparison.Ordinal);
        Assert.Contains("only the attempt's assigned grader grades it", _kit.DbError(
            $"UPDATE assessment.test_attempt_cq_parts SET marks = 1, graded_by = '{setup.Grader.UserId}', graded_at = now() WHERE attempt_id = '{attempt.Id}' AND part_id = '{partId}'"),
            StringComparison.Ordinal);
        Assert.Contains("results are released after the test's window has closed", _kit.DbError(
            $"INSERT INTO assessment.test_result_releases (test_id, released_by, released_at) VALUES ('{test.Id}', '{setup.Reviewer.UserId}', '{test.OpensAt:O}')"), StringComparison.Ordinal);

        // Another class: not found. A Student: forbidden. Without exam.grade: forbidden.
        var outsider = await _kit.AdminAsync(Class9);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Tests}/{test.Id}/grading", outsider), HttpStatusCode.NotFound, AssessmentErrorCodes.TestNotFound);
        await AssertProblemAsync(await ClaimRawAsync(outsider, attempt.Id), HttpStatusCode.NotFound, AssessmentErrorCodes.TestAttemptNotFound);
        await AssertProblemAsync(await ReleaseRawAsync(outsider, test), HttpStatusCode.NotFound, AssessmentErrorCodes.TestNotFound);
        await AssertProblemAsync(await ClaimRawAsync(student, attempt.Id), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Tests}/{test.Id}/grading", student), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await GradeRawAsync(student, attempt.Id, partId, 1, null), HttpStatusCode.Forbidden, "auth.forbidden");
        Api.Db.Execute($"DELETE FROM identity.role_permissions WHERE role_id = '{SystemRoles.AcademicAdminId}' AND permission_id = '{Permissions.Catalog.Single(entry => entry.Code == Permissions.ExamGrade).Id}'");
        await AssertProblemAsync(await ClaimRawAsync(setup.Grader, attempt.Id), HttpStatusCode.Forbidden, "auth.forbidden");
        Assert.Equal(["0"], Api.Db.Column($"SELECT count(*)::text FROM assessment.test_attempt_graders WHERE attempt_id = '{attempt.Id}'"));
    }

    private sealed record Setup(
        TestSessions.SignedIn Author,
        TestSessions.SignedIn Reviewer,
        TestSessions.SignedIn Grader,
        TestSessions.SignedIn OtherGrader,
        Guid Subject,
        ContentItemDetailResponse Mcq,
        Guid McqKey,
        ContentItemDetailResponse Cq);

    /// <summary>
    /// The CQ's author and the test's reviewer (exam managers, content authors and reviewers), two graders (no CQ of theirs),
    /// a published subject with one reserved MCQ (key: option 0) and one published CQ with parts of 3 and 2 marks.
    /// </summary>
    private async Task<Setup> SetupAsync()
    {
        factory.Clock.Reset();
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        _kit.GrantAcademicAdmin(Permissions.ExamManage, Permissions.ExamGrade);
        var grader = await _kit.AdminAsync(Class6);
        var otherGrader = await _kit.AdminAsync(Class6);
        var subject = _kit.PublishedSubject(Class6);
        var mcq = await _kit.PublishAsync(author, reviewer,
            await _kit.CreateQuestionAsync(author, "Subject", subject, $"Mixed MCQ {Guid.NewGuid()}", correct: [0], optionCount: 3));
        await ReadAsync<QuestionReservationResponse>(await Api.SendAsync(HttpMethod.Put, $"{Tests}/question-reservations/{mcq.Item.Id}", author,
            new SetQuestionReservationRequest(true)));
        var key = AssessmentTestKit.Version(mcq, 1).Question!.Options.Single(option => option.IsCorrect).Id;
        var cq = await _kit.PublishAsync(author, reviewer, await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, "/api/v1/content/cq-questions", author,
            new CreateCqQuestionRequest("Subject", subject, [new(_kit.DefaultLanguage, "Mixed CQ", "STEM: read the passage")], "Medium", [],
                [Part(3, 0), Part(2, 1)])), HttpStatusCode.Created));
        return new Setup(author, reviewer, grader, otherGrader, subject, mcq, key, cq);
    }

    private CqPartInput Part(int marks, int index) => new(
        marks,
        [new(_kit.DefaultLanguage, $"PROMPT {index}")],
        [new(_kit.DefaultLanguage, $"SECRET-ANSWER {index}")],
        [new(_kit.DefaultLanguage, $"SECRET-GUIDE {index}")]);

    /// <summary>Created by the CQ's author, published by the reviewer; open now, closing in 10 minutes.</summary>
    private async Task<TestResponse> PublishTestAsync(Setup setup, IReadOnlyList<ContentItemDetailResponse> questions)
    {
        var test = await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Post, Tests, setup.Author, new CreateTestRequest(
            "Subject", setup.Subject, [new(_kit.DefaultLanguage, $"Mixed test {Guid.NewGuid()}", null)], 5, Now.AddMinutes(-1), Now.AddMinutes(10), 1,
            questions.Select(question => question.Item.Id).ToList())), HttpStatusCode.Created);
        return await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Post, $"{Tests}/{test.Id}/publish", setup.Reviewer, new TestActionRequest(test.Version)));
    }

    private async Task<TestSessions.SignedIn> StudentAsync(Guid classId)
    {
        var student = await _kit.StudentAsync(classId);
        factory.Entitlements.Grant(student.UserId, classId);
        return student;
    }

    private async Task<StudentTestAttemptResponse> StartAsync(TestSessions.SignedIn student, Guid testId) =>
        await ReadAsync<StudentTestAttemptResponse>(await Api.SendAsync(HttpMethod.Post, $"{Mine}/tests/{testId}/attempts", student, language: _kit.DefaultLanguage));

    private Task<HttpResponseMessage> SaveCqRawAsync(TestSessions.SignedIn student, Guid attemptId, int position, Guid partId, string? text) =>
        Api.SendAsync(HttpMethod.Put, $"{Mine}/test-attempts/{attemptId}/cq-answers/{position}/parts/{partId}", student, new SaveTestCqAnswerRequest(text));

    private async Task<StudentTestAttemptResponse> SaveCqAsync(TestSessions.SignedIn student, Guid attemptId, int position, Guid partId, string? text) =>
        await ReadAsync<StudentTestAttemptResponse>(await SaveCqRawAsync(student, attemptId, position, partId, text));

    private Task<HttpResponseMessage> ClaimRawAsync(TestSessions.SignedIn caller, Guid attemptId) =>
        Api.SendAsync(HttpMethod.Post, $"{Grading}/{attemptId}/claim", caller);

    private Task<HttpResponseMessage> GradeRawAsync(TestSessions.SignedIn caller, Guid attemptId, Guid partId, int marks, string? comment) =>
        Api.SendAsync(HttpMethod.Put, $"{Grading}/{attemptId}/parts/{partId}", caller, new GradeCqPartRequest(marks, comment));

    private async Task<GradingAttemptResponse> GradeAsync(TestSessions.SignedIn caller, Guid attemptId, Guid partId, int marks, string? comment) =>
        await ReadAsync<GradingAttemptResponse>(await GradeRawAsync(caller, attemptId, partId, marks, comment));

    private Task<HttpResponseMessage> ReleaseRawAsync(TestSessions.SignedIn caller, TestResponse test) =>
        Api.SendAsync(HttpMethod.Post, $"{Tests}/{test.Id}/release-results", caller, new TestActionRequest(test.Version));

    /// <summary>Marking guides never reach a Student; model answers only once released (<paramref name="answers"/>: none expected).</summary>
    private static void AssertNoSecrets(string body, bool answers)
    {
        Assert.DoesNotContain("SECRET-GUIDE", body, StringComparison.Ordinal);
        if (answers)
        {
            Assert.DoesNotContain("SECRET-ANSWER", body, StringComparison.Ordinal);
        }
    }

    private static T Json<T>(string body) =>
        System.Text.Json.JsonSerializer.Deserialize<T>(body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
}

/// <summary>The timed-test API with the answer-save limit lowered to 3 per minute (L6.3), for the throttling test.</summary>
public sealed class AnswerSaveLimitApiFactory : TimedTestApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("RateLimiting:TestAnswerSave:PermitLimit", "3");
    }
}

/// <summary>L6.3: MCQ and CQ answer saves share one per-Student limit (429 with Retry-After) and have request-size limits.</summary>
public sealed class TestAnswerSaveLimitTests(AnswerSaveLimitApiFactory factory) : IClassFixture<AnswerSaveLimitApiFactory>
{
    private readonly AssessmentTestKit _kit = new(factory);

    [Fact]
    public async Task AnswerSaves_ArePerStudent_SharedByMcqAndCq_AndOversizedBodiesAreRefused()
    {
        var api = _kit.Api;
        var classId = AcademicReferenceData.ClassId(7);
        var (author, reviewer) = await _kit.TwoAdminsAsync(classId);
        _kit.GrantAcademicAdmin(Permissions.ExamManage);
        var subject = _kit.PublishedSubject(classId);
        var cq = await _kit.PublishAsync(author, reviewer, await ReadAsync<ContentItemDetailResponse>(await api.SendAsync(HttpMethod.Post, "/api/v1/content/cq-questions", author,
            new CreateCqQuestionRequest("Subject", subject, [new(_kit.DefaultLanguage, "Limit CQ", "Stem")], "Easy", [],
                [new CqPartInput(1, [new(_kit.DefaultLanguage, "Prompt")], [new(_kit.DefaultLanguage, "Answer")], [])])), HttpStatusCode.Created));
        var now = factory.Clock.GetUtcNow();
        var draft = await ReadAsync<TestResponse>(await api.SendAsync(HttpMethod.Post, "/api/v1/tests", author, new CreateTestRequest(
            "Subject", subject, [new(_kit.DefaultLanguage, "Limit test", null)], 5, now.AddMinutes(-1), now.AddMinutes(10), 1, [cq.Item.Id])), HttpStatusCode.Created);
        var test = await ReadAsync<TestResponse>(await api.SendAsync(HttpMethod.Post, $"/api/v1/tests/{draft.Id}/publish", reviewer, new TestActionRequest(draft.Version)));

        async Task<(TestSessions.SignedIn Student, StudentTestAttemptResponse Attempt)> StartAsync()
        {
            var student = await _kit.StudentAsync(classId);
            factory.Entitlements.Grant(student.UserId, classId);
            return (student, await ReadAsync<StudentTestAttemptResponse>(await api.SendAsync(HttpMethod.Post, $"/api/v1/me/tests/{test.Id}/attempts", student, language: _kit.DefaultLanguage)));
        }

        var (first, attempt) = await StartAsync();
        var question = attempt.Questions.Single();
        var url = $"/api/v1/me/test-attempts/{attempt.Id}/cq-answers/{question.Position}/parts/{question.CqParts![0].PartId}";

        // Request-size limits on both save endpoints: the metadata, and RequestBodyLimitMiddleware enforces them on the in-memory
        // test server too (413; the real-socket checks are in AnswerSaveHttpBoundaryTests). An oversized answer is never stored.
        var limits = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText!.Contains("test-attempts/{attemptId:guid}/", StringComparison.Ordinal)
                && endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains("PUT"))
            .Select(endpoint => (endpoint.RoutePattern.RawText!.Contains("cq-answers", StringComparison.Ordinal), endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize))
            .Order().ToArray();
        Assert.Equal([(false, (long?)(16 * 1024)), (true, (long?)(64 * 1024))], limits);

        // Three saves per window, MCQ and CQ together (a CQ position refused by the MCQ endpoint still counts).
        await ReadAsync<StudentTestAttemptResponse>(await api.SendAsync(HttpMethod.Put, url, first, new SaveTestCqAnswerRequest("one")));
        await AssertProblemAsync(await api.SendAsync(HttpMethod.Put, $"/api/v1/me/test-attempts/{attempt.Id}/answers/{question.Position}", first, new SaveTestAnswerRequest([])),
            HttpStatusCode.BadRequest, AssessmentErrorCodes.TestAttemptInvalidAnswer);
        await ReadAsync<StudentTestAttemptResponse>(await api.SendAsync(HttpMethod.Put, url, first, new SaveTestCqAnswerRequest("two")));
        using var limited = await api.SendAsync(HttpMethod.Put, url, first, new SaveTestCqAnswerRequest("three"));
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter is not null);
        Assert.Contains("rate_limit.exceeded", await limited.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(["two"], api.Db.Column($"SELECT answer_text FROM assessment.test_attempt_cq_parts WHERE attempt_id = '{attempt.Id}'"));

        // Another Student has their own limit.
        var (second, other) = await StartAsync();
        var otherQuestion = other.Questions.Single();
        var otherUrl = $"/api/v1/me/test-attempts/{other.Id}/cq-answers/{otherQuestion.Position}/parts/{otherQuestion.CqParts![0].PartId}";
        await ReadAsync<StudentTestAttemptResponse>(await api.SendAsync(HttpMethod.Put, otherUrl, second, new SaveTestCqAnswerRequest("mine")));
        await AssertProblemAsync(await api.SendRawAsync(HttpMethod.Put, otherUrl, second, $"{{\"text\":\"{new string('x', 70 * 1024)}\"}}"),
            HttpStatusCode.RequestEntityTooLarge, ErrorCodes.PayloadTooLarge);

        Assert.Equal(["mine"], api.Db.Column($"SELECT answer_text FROM assessment.test_attempt_cq_parts WHERE attempt_id = '{other.Id}'"));
    }
}

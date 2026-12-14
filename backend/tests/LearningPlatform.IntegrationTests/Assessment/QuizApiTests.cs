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
/// L5 practice quizzes (owner decisions of 2026-12-14) through the real API against a DISPOSABLE database: the admin
/// lifecycle (quiz.manage, Draft-only edits by the author, publish by another quiz manager (reviewer ≠ author), publish
/// checks, unpublish, archive, preview with content.preview, audit),
/// the Student side (approved class first, entitlement or preview second; never the key before submission), randomized
/// selection from the published pool, one InProgress attempt per Student and quiz under concurrent starts, grading once
/// under concurrent submits, and historical attempts that keep their exact question versions after a key correction.
/// </summary>
public sealed class QuizApiTests(StudentContentApiFactory factory) : IClassFixture<StudentContentApiFactory>
{
    private const string Quizzes = "/api/v1/quizzes";
    private const string Mine = "/api/v1/me";
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AssessmentTestKit _kit = new(factory);

    private AcademicTestClient Api => _kit.Api;

    [Fact]
    public async Task Quiz_Lifecycle_DraftEdits_PublishChecks_Unpublish_Archive_Audited()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        var subject = _kit.PublishedSubject(Class6);
        var quiz = await CreateQuizAsync(author, "Subject", subject, "Practice", (null, 2));
        Assert.Equal(("Draft", false, 2, 0), (quiz.Status, quiz.IsPreview, quiz.QuestionCount, quiz.Rules[0].Available));

        // Not enough published questions: refused, nothing changes.
        await AssertProblemAsync(await ActionAsync(reviewer, quiz, "publish"), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.QuizNotEnoughQuestions);
        await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Subject", subject, $"Q1 {Guid.NewGuid()}", difficulty: "Easy"));
        await _kit.CreateQuestionAsync(author, "Subject", subject, $"Draft only {Guid.NewGuid()}"); // a Draft is never in the pool
        await AssertProblemAsync(await ActionAsync(reviewer, quiz, "publish"), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.QuizNotEnoughQuestions);
        // A question below the anchor counts (a chapter of the subject).
        var chapter = _kit.PublishedChapter(subject);
        await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Chapter", chapter, $"Q2 {Guid.NewGuid()}", difficulty: "Hard"));

        // Edit the Draft: a difficulty rule plus an "any" rule.
        quiz = await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Put, $"{Quizzes}/{quiz.Id}", author,
            new UpdateQuizRequest(quiz.Version, [new(_kit.DefaultLanguage, "Practice set", "Two questions")], [new("Hard", 1), new(null, 1)])));
        Assert.Equal([(1, "Hard", 1, 1), (2, (string?)null, 1, 2)], quiz.Rules.Select(rule => (rule.Position, rule.Difficulty, rule.QuestionCount, rule.Available)));

        var published = await ReadAsync<QuizResponse>(await ActionAsync(reviewer, quiz, "publish"));
        Assert.Equal("Published", published.Status);
        Assert.NotNull(published.PublishedAt);
        // A Published quiz is not edited; a stale token is refused.
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{Quizzes}/{quiz.Id}", author,
            new UpdateQuizRequest(published.Version, [new(_kit.DefaultLanguage, "X", null)], [new(null, 1)])), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.QuizNotEditable);
        await AssertProblemAsync(await ActionAsync(author, quiz, "unpublish"), HttpStatusCode.Conflict, AssessmentErrorCodes.QuizVersionConflict);

        var preview = await SetPreviewAsync(author, published, true);
        var unpublished = await ReadAsync<QuizResponse>(await ActionAsync(author, preview, "unpublish"));
        Assert.Equal(("Draft", false), (unpublished.Status, unpublished.IsPreview));
        var archived = await ReadAsync<QuizResponse>(await ActionAsync(author, unpublished, "archive"));
        Assert.Equal("Archived", archived.Status);
        await AssertProblemAsync(await ActionAsync(reviewer, archived, "publish"), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.QuizArchived);
        Assert.Contains("an Archived quiz is final", _kit.DbError($"UPDATE assessment.quizzes SET status = 'Draft' WHERE id = '{quiz.Id}'"), StringComparison.Ordinal);
        Assert.Contains("is not allowed", _kit.DbError($"DELETE FROM assessment.quizzes WHERE id = '{quiz.Id}'"), StringComparison.Ordinal);

        Assert.Equal(
            ["assessment.quiz_created", "assessment.quiz_updated", "assessment.quiz_published", "assessment.quiz_preview_set", "assessment.quiz_unpublished", "assessment.quiz_archived"],
            Api.Db.Column($"SELECT action FROM audit.audit_logs WHERE entity_type = 'quiz' AND entity_id = '{quiz.Id}' ORDER BY occurred_at, id"));
    }

    [Fact]
    public async Task Quiz_Publish_NeedsAVisibleAnchor_AndADefaultLanguageTitle_AndTheDatabaseKeepsTextsDraftOnly()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        var subject = _kit.PublishedSubject(Class6);
        await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Subject", subject, $"Q {Guid.NewGuid()}"));
        var otherOnly = await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Post, Quizzes, author,
            new CreateQuizRequest("Subject", subject, [new(_kit.OtherLanguage, "Only other", null)], [new(null, 1)])), HttpStatusCode.Created);
        await AssertProblemAsync(await ActionAsync(reviewer, otherOnly, "publish"), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.QuizTitleRequiredLanguage);

        var hidden = _kit.PublishedSubject(Class6);
        var onHidden = await CreateQuizAsync(author, "Subject", hidden, "Hidden", (null, 1));
        Api.Db.Execute($"UPDATE academic.subjects SET status = 'Archived' WHERE id = '{hidden}'");
        await AssertProblemAsync(await ActionAsync(reviewer, onHidden, "publish"), HttpStatusCode.UnprocessableEntity, ContentErrorCodes.AnchorNotPublished);

        var good = await ReadAsync<QuizResponse>(await ActionAsync(reviewer, await CreateQuizAsync(author, "Subject", subject, "Good", (null, 1)), "publish"));
        Assert.Contains("only while the quiz is a Draft", _kit.DbError($"UPDATE assessment.quiz_translations SET title = 'x' WHERE quiz_id = '{good.Id}'"), StringComparison.Ordinal);
        Assert.Contains("only while the quiz is a Draft", _kit.DbError($"DELETE FROM assessment.quiz_rules WHERE quiz_id = '{good.Id}'"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Quiz_Permissions_QuizManageWrites_PreviewNeedsContentPreview_ReadsNeedEither_ClassScope()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        var subject = _kit.PublishedSubject(Class6);
        await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Subject", subject, $"Q {Guid.NewGuid()}"));
        var quiz = await ReadAsync<QuizResponse>(await ActionAsync(reviewer, await CreateQuizAsync(author, "Subject", subject, "Scoped", (null, 1)), "publish"));
        var outsider = await _kit.AdminAsync(Class9);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Quizzes}/{quiz.Id}", outsider), HttpStatusCode.NotFound, AssessmentErrorCodes.QuizNotFound);
        await AssertProblemAsync(await ActionAsync(outsider, quiz, "unpublish"), HttpStatusCode.NotFound, AssessmentErrorCodes.QuizNotFound);

        // content.preview only: reads and the designation, no other write.
        _kit.ResetPermissions();
        _kit.GrantAcademicAdmin(Permissions.ContentPreview);
        Assert.Equal(quiz.Id, (await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Get, $"{Quizzes}/{quiz.Id}", author))).Id);
        await AssertProblemAsync(await ActionAsync(author, quiz, "unpublish"), HttpStatusCode.Forbidden, "auth.forbidden");
        var set = await SetPreviewAsync(author, quiz, true);
        Assert.True(set.IsPreview);

        // quiz.manage only: writes, no designation.
        _kit.ResetPermissions();
        _kit.GrantAcademicAdmin(Permissions.QuizManage);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{Quizzes}/{quiz.Id}/preview", author, new SetQuizPreviewRequest(false, set.Version)), HttpStatusCode.Forbidden, "auth.forbidden");

        // Neither: no read. A Student never reaches the admin API.
        _kit.ResetPermissions();
        _kit.GrantAcademicAdmin(Permissions.ContentAuthor);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Quizzes}/{quiz.Id}", author), HttpStatusCode.Forbidden, "auth.forbidden");
        var student = await _kit.StudentAsync(Class6);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Quizzes}?anchorKind=Subject&anchorId={subject}", student), HttpStatusCode.Forbidden, "auth.forbidden");

        // A preview needs a Published quiz.
        _kit.GrantAcademicAdmin(Permissions.QuizManage, Permissions.ContentPreview);
        var draft = await CreateQuizAsync(author, "Subject", subject, "Draft", (null, 1));
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{Quizzes}/{draft.Id}/preview", author, new SetQuizPreviewRequest(true, draft.Version)),
            HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.QuizPreviewNotPublished);
    }

    [Fact]
    public async Task Quiz_ReviewerIsNeverTheAuthor_AnotherQuizManagerPublishes_EditsAreTheAuthors_DatabaseEnforcesIt()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        var subject = _kit.PublishedSubject(Class6);
        await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Subject", subject, $"Q {Guid.NewGuid()}"));
        var quiz = await CreateQuizAsync(author, "Subject", subject, "Reviewed", (null, 1));
        Assert.Equal((author.UserId, (Guid?)null), (quiz.CreatedBy, quiz.PublishedBy));

        // The author holds quiz.manage but never publishes their own quiz: refused before anything else, nothing changes.
        await AssertProblemAsync(await ActionAsync(author, quiz, "publish"), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.QuizSelfPublishForbidden);
        var unchanged = await GetQuizAsync(author, quiz.Id);
        Assert.Equal(("Draft", quiz.Version), (unchanged.Status, unchanged.Version));
        // The Draft is the author's: another quiz manager does not rewrite it (and then approve their own rules).
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Put, $"{Quizzes}/{quiz.Id}", reviewer,
            new UpdateQuizRequest(quiz.Version, [new(_kit.DefaultLanguage, "Rewritten", null)], [new(null, 1)])), HttpStatusCode.Forbidden, AssessmentErrorCodes.QuizAuthorOnly);

        // A different quiz manager reviews and publishes it; the approval is recorded and audited under the reviewer.
        var published = await ReadAsync<QuizResponse>(await ActionAsync(reviewer, quiz, "publish"));
        Assert.Equal(("Published", author.UserId, (Guid?)reviewer.UserId), (published.Status, published.CreatedBy, published.PublishedBy));
        Assert.Equal([$"{reviewer.UserId}|{author.UserId}"], Api.Db.Column(
            $"SELECT actor_user_id::text || '|' || (changes ->> 'authorId') FROM audit.audit_logs WHERE entity_id = '{quiz.Id}' AND action = 'assessment.quiz_published'"));

        // Unpublished, the author edits the Draft again; a republish needs a reviewer again.
        var draft = await ReadAsync<QuizResponse>(await ActionAsync(author, published, "unpublish"));
        draft = await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Put, $"{Quizzes}/{quiz.Id}", author,
            new UpdateQuizRequest(draft.Version, [new(_kit.DefaultLanguage, "Reviewed again", null)], [new(null, 1)])));
        await AssertProblemAsync(await ActionAsync(author, draft, "publish"), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.QuizSelfPublishForbidden);
        Assert.Equal("Published", (await ReadAsync<QuizResponse>(await ActionAsync(reviewer, draft, "publish"))).Status);

        // SuperAdmin is bound too (it holds every permission implicitly).
        var superAdmin = await TestSessions.CreateAsync(factory);
        var own = await CreateQuizAsync(superAdmin, "Subject", subject, "SuperAdmin's", (null, 1));
        await AssertProblemAsync(await ActionAsync(superAdmin, own, "publish"), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.QuizSelfPublishForbidden);
        Assert.Equal((Guid?)author.UserId, (await ReadAsync<QuizResponse>(await ActionAsync(author, own, "publish"))).PublishedBy);

        // The database refuses a self-approval, a publish without a publisher and a publisher changed outside publishing.
        var other = await CreateQuizAsync(author, "Subject", subject, "Direct", (null, 1));
        Assert.Contains("ck_quizzes_publisher_not_author", _kit.DbError(
            $"UPDATE assessment.quizzes SET status = 'Published', published_at = now(), published_by = created_by WHERE id = '{other.Id}'"), StringComparison.Ordinal);
        Assert.Contains("ck_quizzes_status_fields", _kit.DbError(
            $"UPDATE assessment.quizzes SET status = 'Published', published_at = now() WHERE id = '{other.Id}'"), StringComparison.Ordinal);
        Assert.Contains("set only by publishing", _kit.DbError(
            $"UPDATE assessment.quizzes SET published_by = '{superAdmin.UserId}' WHERE id = '{quiz.Id}'"), StringComparison.Ordinal);

        // Unauthorized callers are still refused before any reviewer rule: outside the class, Students, no quiz.manage.
        var outsider = await _kit.AdminAsync(Class9);
        await AssertProblemAsync(await ActionAsync(outsider, other, "publish"), HttpStatusCode.NotFound, AssessmentErrorCodes.QuizNotFound);
        var student = await _kit.StudentAsync(Class6);
        await AssertProblemAsync(await ActionAsync(student, other, "publish"), HttpStatusCode.Forbidden, "auth.forbidden");
        _kit.ResetPermissions();
        _kit.GrantAcademicAdmin(Permissions.ContentPreview, Permissions.ContentReview);
        await AssertProblemAsync(await ActionAsync(reviewer, other, "publish"), HttpStatusCode.Forbidden, "auth.forbidden");
        Assert.Equal("Draft", Api.Db.Single($"SELECT status FROM assessment.quizzes WHERE id = '{other.Id}'"));
    }

    [Fact]
    public async Task Quiz_UnpublishAndArchiveClearThePublisher_ARepublishRecordsANewIndependentReviewer_TheDatabaseRequiresIt()
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(Class6);
        var secondReviewer = await _kit.AdminAsync(Class6); // a third quiz manager (the role's grants)
        var subject = _kit.PublishedSubject(Class6);
        await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Subject", subject, $"Q {Guid.NewGuid()}"));
        var quiz = await CreateQuizAsync(author, "Subject", subject, "Lifecycle", (null, 1));
        string Publisher() => Api.Db.Single($"SELECT coalesce(published_by::text, '-') FROM assessment.quizzes WHERE id = '{quiz.Id}'");

        // Publish: the reviewer is the current publisher.
        var first = await ReadAsync<QuizResponse>(await ActionAsync(reviewer, quiz, "publish"));
        Assert.Equal((Guid?)reviewer.UserId, first.PublishedBy);
        Assert.Equal(reviewer.UserId.ToString(), Publisher());

        // Unpublish: the publisher is cleared (the audit event keeps who it was).
        var draft = await ReadAsync<QuizResponse>(await ActionAsync(reviewer, first, "unpublish"));
        Assert.Equal(("Draft", (Guid?)null), (draft.Status, draft.PublishedBy));
        Assert.Equal("-", Publisher());

        // A direct republish with only the columns the API may update (status, published_at, updated_at) cannot reuse the
        // previous approval: the database requires a newly assigned publisher; and never the author.
        Assert.Contains("ck_quizzes_status_fields", _kit.DbError(
            $"UPDATE assessment.quizzes SET status = 'Published', published_at = now(), updated_at = now() WHERE id = '{quiz.Id}'"), StringComparison.Ordinal);
        Assert.Contains("ck_quizzes_publisher_not_author", _kit.DbError(
            $"UPDATE assessment.quizzes SET status = 'Published', published_at = now(), published_by = created_by WHERE id = '{quiz.Id}'"), StringComparison.Ordinal);
        // A Draft never holds a publisher.
        Assert.Contains("set only by publishing", _kit.DbError(
            $"UPDATE assessment.quizzes SET published_by = '{reviewer.UserId}' WHERE id = '{quiz.Id}'"), StringComparison.Ordinal);

        // The author still cannot republish; a new independent reviewer does and is recorded.
        await AssertProblemAsync(await ActionAsync(author, draft, "publish"), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.QuizSelfPublishForbidden);
        var again = await ReadAsync<QuizResponse>(await ActionAsync(secondReviewer, draft, "publish"));
        Assert.Equal(("Published", (Guid?)secondReviewer.UserId), (again.Status, again.PublishedBy));
        Assert.Equal(secondReviewer.UserId.ToString(), Publisher());
        // While Published the publisher is neither cleared nor replaced outside the lifecycle.
        Assert.Contains("set only by publishing", _kit.DbError(
            $"UPDATE assessment.quizzes SET published_by = NULL WHERE id = '{quiz.Id}'"), StringComparison.Ordinal);
        Assert.Contains("set only by publishing", _kit.DbError(
            $"UPDATE assessment.quizzes SET published_by = '{reviewer.UserId}' WHERE id = '{quiz.Id}'"), StringComparison.Ordinal);

        // Archive clears it too.
        var archived = await ReadAsync<QuizResponse>(await ActionAsync(reviewer, again, "archive"));
        Assert.Equal(("Archived", (Guid?)null), (archived.Status, archived.PublishedBy));
        Assert.Equal("-", Publisher());

        // The audit history keeps every approval and every cleared publisher.
        Assert.Equal([reviewer.UserId.ToString(), secondReviewer.UserId.ToString()], Api.Db.Column(
            $"SELECT actor_user_id::text FROM audit.audit_logs WHERE entity_id = '{quiz.Id}' AND action = 'assessment.quiz_published' ORDER BY occurred_at, id"));
        Assert.Equal([reviewer.UserId.ToString(), secondReviewer.UserId.ToString()], Api.Db.Column(
            $"SELECT changes ->> 'publisherCleared' FROM audit.audit_logs WHERE entity_id = '{quiz.Id}' AND action IN ('assessment.quiz_unpublished', 'assessment.quiz_archived') ORDER BY occurred_at, id"));
    }

    [Fact]
    public async Task Student_ALockedQuizIs403_APreviewOrAnEntitlementOpensIt_OtherClassesAre404()
    {
        var (author, reviewer, subject) = await PoolAsync(Class6, 3);
        var locked = await PublishedQuizAsync(author, reviewer, subject, "Locked", (null, 2));
        var preview = await SetPreviewAsync(author, await PublishedQuizAsync(author, reviewer, subject, "Free", (null, 2)), true);
        await CreateQuizAsync(author, "Subject", subject, "Draft quiz", (null, 1));
        var student = await _kit.StudentAsync(Class6);
        var other = await _kit.StudentAsync(Class9);

        var list = await ReadAsync<PagedResponse<StudentQuizResponse>>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/quizzes?anchorKind=Subject&anchorId={subject}", student, language: _kit.DefaultLanguage));
        Assert.Equal([(locked.Id, "Locked"), (preview.Id, "Preview")], list.Items.Select(row => (row.Id, row.Access)));
        Assert.All(list.Items, row => Assert.Equal((2, false, (Guid?)null), (row.QuestionCount, row.IsFallback, row.InProgressAttemptId)));

        await AssertProblemAsync(await StartRawAsync(student, locked.Id), HttpStatusCode.Forbidden, ContentErrorCodes.SubscriptionRequired);
        await AssertProblemAsync(await StartRawAsync(other, preview.Id), HttpStatusCode.NotFound, AssessmentErrorCodes.QuizNotFound);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/quizzes?anchorKind=Subject&anchorId={subject}", other), HttpStatusCode.NotFound, ContentErrorCodes.AnchorNotFound);
        var staff = await _kit.AdminAsync(Class6);
        await AssertProblemAsync(await StartRawAsync(staff, preview.Id), HttpStatusCode.Forbidden, "auth.forbidden");

        Assert.Equal("InProgress", (await StartAsync(student, preview.Id)).Status);
        factory.Entitlements.Grant(student.UserId, Class6);
        Assert.Equal("InProgress", (await StartAsync(student, locked.Id)).Status);
        var subscribed = await ReadAsync<PagedResponse<StudentQuizResponse>>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/quizzes?anchorKind=Subject&anchorId={subject}", student));
        Assert.All(subscribed.Items, row => Assert.Equal("Subscribed", row.Access));

        // Unpublishing hides the quiz and its InProgress attempt; the subject's withdrawal of approval does the same.
        var attempt = await StartAsync(student, preview.Id);
        await ActionAsync(author, await GetQuizAsync(author, preview.Id), "unpublish");
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/quiz-attempts/{attempt.Id}", student), HttpStatusCode.NotFound, AssessmentErrorCodes.AttemptNotFound);
    }

    [Fact]
    public async Task Attempt_NeverRevealsTheKeyBeforeSubmission_IsGradedOnce_AndRevealsAfter()
    {
        var (author, reviewer, subject) = await PoolAsync(Class6, 0);
        var single = await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Subject", subject, $"Single {Guid.NewGuid()}", correct: [2], optionCount: 4));
        var multiple = await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Subject", subject, $"Multiple {Guid.NewGuid()}", correct: [0, 1], optionCount: 3));
        var quiz = await SetPreviewAsync(author, await PublishedQuizAsync(author, reviewer, subject, "Graded", (null, 2)), true);
        var student = await _kit.StudentAsync(Class6);

        using var started = await StartRawAsync(student, quiz.Id);
        var startedBody = await started.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);
        var attempt = System.Text.Json.JsonSerializer.Deserialize<StudentQuizAttemptResponse>(startedBody, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        Assert.Equal(("InProgress", 2, (int?)null), (attempt.Status, attempt.QuestionCount, attempt.CorrectCount));
        Assert.All(attempt.Questions, question => Assert.Equal(((IReadOnlyList<Guid>?)null, (bool?)null, (IReadOnlyList<Guid>?)null, (string?)null),
            (question.SelectedOptionIds, question.IsCorrect, question.CorrectOptionIds, question.Explanation)));
        Assert.DoesNotContain("Because", startedBody, StringComparison.Ordinal);
        Assert.DoesNotContain("isCorrect\":true", startedBody, StringComparison.Ordinal);
        Assert.Equal([true, false], attempt.Questions.OrderBy(question => question.Options.Count).Select(question => question.SelectMultiple));

        // Answers: the single-answer question wrong, the multiple-answer question right. Invalid answers are refused first.
        var keys = Keys(single, multiple);
        var singleQuestion = attempt.Questions.Single(question => question.Options.Count == 4);
        var multipleQuestion = attempt.Questions.Single(question => question.Options.Count == 3);
        await AssertProblemAsync(await SubmitRawAsync(student, attempt.Id, [new(singleQuestion.Position, singleQuestion.Options.Take(2).Select(option => option.Id).ToList())]),
            HttpStatusCode.BadRequest, AssessmentErrorCodes.AttemptInvalidAnswer);
        await AssertProblemAsync(await SubmitRawAsync(student, attempt.Id, [new(singleQuestion.Position, [Guid.NewGuid()])]),
            HttpStatusCode.BadRequest, AssessmentErrorCodes.AttemptInvalidAnswer);
        await AssertProblemAsync(await SubmitRawAsync(student, attempt.Id, [new(99, [])]), HttpStatusCode.BadRequest, AssessmentErrorCodes.AttemptInvalidAnswer);

        var wrong = singleQuestion.Options.First(option => !keys.Contains(option.Id)).Id;
        var right = multipleQuestion.Options.Where(option => keys.Contains(option.Id)).Select(option => option.Id).ToList();
        var submitted = await ReadAsync<StudentQuizAttemptResponse>(await SubmitRawAsync(student, attempt.Id,
            [new(singleQuestion.Position, [wrong]), new(multipleQuestion.Position, right)]));
        Assert.Equal(("Submitted", (int?)1), (submitted.Status, submitted.CorrectCount));
        var gradedSingle = submitted.Questions.Single(question => question.Position == singleQuestion.Position);
        var gradedMultiple = submitted.Questions.Single(question => question.Position == multipleQuestion.Position);
        Assert.False(gradedSingle.IsCorrect);
        Assert.Equal([wrong], gradedSingle.SelectedOptionIds!);
        Assert.Single(gradedSingle.CorrectOptionIds!);
        Assert.True(gradedMultiple.IsCorrect);
        Assert.Equal(right.Order(), gradedMultiple.CorrectOptionIds!.Order());
        Assert.All(submitted.Questions, question => Assert.StartsWith("Because", question.Explanation, StringComparison.Ordinal));

        await AssertProblemAsync(await SubmitRawAsync(student, attempt.Id, []), HttpStatusCode.Conflict, AssessmentErrorCodes.AttemptAlreadySubmitted);
        Assert.Contains("from InProgress to Submitted", _kit.DbError($"UPDATE assessment.quiz_attempts SET correct_count = 2 WHERE id = '{attempt.Id}'"), StringComparison.Ordinal);
        Assert.Contains("written once", _kit.DbError($"UPDATE assessment.attempt_questions SET is_correct = true WHERE attempt_id = '{attempt.Id}'"), StringComparison.Ordinal);

        // Another Student never sees it; the list shows the result.
        var other = await _kit.StudentAsync(Class6);
        await AssertProblemAsync(await Api.SendAsync(HttpMethod.Get, $"{Mine}/quiz-attempts/{attempt.Id}", other), HttpStatusCode.NotFound, AssessmentErrorCodes.AttemptNotFound);
        var list = await ReadAsync<PagedResponse<StudentQuizResponse>>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/quizzes?anchorKind=Subject&anchorId={subject}", student));
        Assert.Equal((attempt.Id, 1, 2), (list.Items.Single().LastResult!.AttemptId, list.Items.Single().LastResult!.CorrectCount, list.Items.Single().LastResult!.QuestionCount));
    }

    [Fact]
    public async Task Attempt_ConcurrentStartsMakeOneAttempt_ConcurrentSubmitsGradeOnce()
    {
        var (author, reviewer, subject) = await PoolAsync(Class6, 3);
        var quiz = await SetPreviewAsync(author, await PublishedQuizAsync(author, reviewer, subject, "Concurrent", (null, 3)), true);
        var student = await _kit.StudentAsync(Class6);

        var starts = await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ => await StartAsync(student, quiz.Id)));
        Assert.Single(starts.Select(attempt => attempt.Id).Distinct());
        Assert.Equal("1", Api.Db.Single($"SELECT count(*) FROM assessment.quiz_attempts WHERE quiz_id = '{quiz.Id}' AND student_id = '{student.UserId}'"));

        var attempt = starts[0];
        var answers = attempt.Questions.Select(question => new QuizAnswerInput(question.Position, [question.Options[0].Id])).ToList();
        var submits = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            using var response = await SubmitRawAsync(student, attempt.Id, answers);
            return response.StatusCode;
        }));
        Assert.Equal(1, submits.Count(status => status == HttpStatusCode.OK));
        Assert.Equal(4, submits.Count(status => status == HttpStatusCode.Conflict));
        Assert.Equal("Submitted|3", Api.Db.Single($"SELECT status || '|' || (SELECT count(*) FROM assessment.attempt_questions WHERE attempt_id = a.id AND selected_option_ids IS NOT NULL) FROM assessment.quiz_attempts a WHERE id = '{attempt.Id}'"));

        // After submission a new attempt starts fresh.
        Assert.NotEqual(attempt.Id, (await StartAsync(student, quiz.Id)).Id);
    }

    [Fact]
    public async Task Attempt_IsRandomizedFromThePool_AndKeepsItsExactVersions_AfterAKeyCorrection()
    {
        var (author, reviewer, subject) = await PoolAsync(Class6, 0);
        var questions = new List<ContentItemDetailResponse>();
        for (var index = 0; index < 5; index++)
        {
            questions.Add(await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Subject", subject, $"Pool {index} {Guid.NewGuid()}", correct: [0], optionCount: 4)));
        }

        var quiz = await SetPreviewAsync(author, await PublishedQuizAsync(author, reviewer, subject, "Random", (null, 3)), true);
        var orders = new HashSet<string>();
        var picked = new HashSet<Guid>();
        ContentItemDetailResponse? corrected = null;
        StudentQuizAttemptResponse? historic = null;
        TestSessions.SignedIn? historicStudent = null;
        for (var round = 0; round < 6; round++)
        {
            var student = await _kit.StudentAsync(Class6);
            var attempt = await StartAsync(student, quiz.Id);
            Assert.Equal(3, attempt.Questions.Select(question => question.Stem).Distinct().Count());
            orders.Add(string.Join(",", attempt.Questions.SelectMany(question => question.Options.Select(option => option.Id))));
            foreach (var row in Api.Db.Column($"SELECT item_id::text FROM assessment.attempt_questions WHERE attempt_id = '{attempt.Id}'"))
            {
                picked.Add(Guid.Parse(row));
            }

            if (round == 0)
            {
                // Grade it against v1 (every option 0 is correct in v1), then correct one question's key (a new version).
                var keys = Keys([.. questions]);
                historic = await ReadAsync<StudentQuizAttemptResponse>(await SubmitRawAsync(student, attempt.Id,
                    attempt.Questions.Select(question => new QuizAnswerInput(question.Position, [question.Options.First(option => keys.Contains(option.Id)).Id])).ToList()));
                Assert.Equal(3, historic.CorrectCount);
                historicStudent = student;
                var target = questions.First(question =>
                    Api.Db.Single($"SELECT count(*) FROM assessment.attempt_questions WHERE attempt_id = '{attempt.Id}' AND item_id = '{question.Item.Id}'") == "1");
                corrected = await CorrectAsync(author, reviewer, target);
            }
        }

        Assert.True(orders.Count > 1, "Six attempts produced the same question and option order.");
        Assert.True(picked.Count > 3, "Six attempts picked the same three questions.");
        // The historical attempt is unchanged: same versions, same grade, never re-graded.
        var reread = await ReadAsync<StudentQuizAttemptResponse>(await Api.SendAsync(HttpMethod.Get, $"{Mine}/quiz-attempts/{historic!.Id}", historicStudent!));
        Assert.Equal((3, true), (reread.CorrectCount!.Value, reread.Questions.All(question => question.IsCorrect == true)));
        var v1 = AssessmentTestKit.Version(corrected!, 1).Id;
        Assert.Equal("1", Api.Db.Single($"SELECT count(*) FROM assessment.attempt_questions WHERE attempt_id = '{historic.Id}' AND version_id = '{v1}'"));
        // Later attempts never pin the superseded version.
        Assert.Equal("0", Api.Db.Single($"SELECT count(*) FROM assessment.attempt_questions WHERE item_id = '{corrected!.Item.Id}' AND version_id = '{v1}' AND attempt_id <> '{historic.Id}'"));
        Assert.Contains("a Published McqQuestion version", _kit.DbError(
            $"INSERT INTO assessment.attempt_questions (attempt_id, position, item_id, version_id, option_order) SELECT id, 1, '{corrected.Item.Id}', '{v1}', ARRAY[]::uuid[] FROM assessment.quiz_attempts WHERE quiz_id = '{quiz.Id}' AND status = 'InProgress' LIMIT 1"),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pool_LeavesOutWithdrawnQuestions_HiddenAnchors_AndOtherDifficulties()
    {
        var (author, reviewer, subject) = await PoolAsync(Class6, 0);
        var easy = await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Subject", subject, $"Easy {Guid.NewGuid()}", difficulty: "Easy"));
        var withdrawn = await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Subject", subject, $"Withdrawn {Guid.NewGuid()}", difficulty: "Easy"));
        await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post,
            $"/api/v1/content/items/{withdrawn.Item.Id}/versions/{AssessmentTestKit.Version(withdrawn, 1).Id}/withdraw", reviewer,
            new WithdrawContentRequest(AssessmentTestKit.Version(withdrawn, 1).Version, "FactualError", "Wrong key.")));
        var chapter = _kit.PublishedChapter(subject);
        await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Chapter", chapter, $"Hidden {Guid.NewGuid()}", difficulty: "Easy"));
        Api.Db.Execute($"UPDATE academic.chapters SET status = 'Archived' WHERE id = '{chapter}'");
        await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Subject", subject, $"Hard {Guid.NewGuid()}", difficulty: "Hard"));

        var quiz = await CreateQuizAsync(author, "Subject", subject, "Easy only", ("Easy", 2));
        Assert.Equal(1, quiz.Rules.Single().Available);
        await AssertProblemAsync(await ActionAsync(reviewer, quiz, "publish"), HttpStatusCode.UnprocessableEntity, AssessmentErrorCodes.QuizNotEnoughQuestions);
        var one = await ReadAsync<QuizResponse>(await ActionAsync(reviewer, await CreateQuizAsync(author, "Subject", subject, "Easy one", ("Easy", 1)), "publish"));
        var student = await _kit.StudentAsync(Class6);
        factory.Entitlements.Grant(student.UserId, Class6);
        var attempt = await StartAsync(student, one.Id);
        Assert.Equal(easy.Item.Id.ToString(), Api.Db.Single($"SELECT item_id::text FROM assessment.attempt_questions WHERE attempt_id = '{attempt.Id}'"));
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>Two admins, a published subject of the class and <paramref name="questions"/> published questions on it.</summary>
    private async Task<(TestSessions.SignedIn Author, TestSessions.SignedIn Reviewer, Guid Subject)> PoolAsync(Guid classId, int questions)
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(classId);
        var subject = _kit.PublishedSubject(classId);
        for (var index = 0; index < questions; index++)
        {
            await _kit.PublishAsync(author, reviewer, await _kit.CreateQuestionAsync(author, "Subject", subject, $"Pool question {index} {Guid.NewGuid()}"));
        }

        return (author, reviewer, subject);
    }

    private async Task<QuizResponse> CreateQuizAsync(TestSessions.SignedIn caller, string kind, Guid anchor, string title, params (string? Difficulty, int Count)[] rules) =>
        await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Post, Quizzes, caller,
            new CreateQuizRequest(kind, anchor, [new(_kit.DefaultLanguage, title, null)], rules.Select(rule => new QuizRuleInput(rule.Difficulty, rule.Count)).ToList())),
            HttpStatusCode.Created);

    /// <summary>Created by the author, published by the reviewer (reviewer ≠ author).</summary>
    private async Task<QuizResponse> PublishedQuizAsync(
        TestSessions.SignedIn author, TestSessions.SignedIn reviewer, Guid subject, string title, params (string? Difficulty, int Count)[] rules) =>
        await ReadAsync<QuizResponse>(await ActionAsync(reviewer, await CreateQuizAsync(author, "Subject", subject, title, rules), "publish"));

    private async Task<QuizResponse> GetQuizAsync(TestSessions.SignedIn caller, Guid quizId) =>
        await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Get, $"{Quizzes}/{quizId}", caller));

    private Task<HttpResponseMessage> ActionAsync(TestSessions.SignedIn caller, QuizResponse quiz, string action) =>
        Api.SendAsync(HttpMethod.Post, $"{Quizzes}/{quiz.Id}/{action}", caller, new QuizActionRequest(quiz.Version));

    private async Task<QuizResponse> SetPreviewAsync(TestSessions.SignedIn caller, QuizResponse quiz, bool preview) =>
        await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Put, $"{Quizzes}/{quiz.Id}/preview", caller, new SetQuizPreviewRequest(preview, quiz.Version)));

    private Task<HttpResponseMessage> StartRawAsync(TestSessions.SignedIn student, Guid quizId) =>
        Api.SendAsync(HttpMethod.Post, $"{Mine}/quizzes/{quizId}/attempts", student, language: _kit.DefaultLanguage);

    private async Task<StudentQuizAttemptResponse> StartAsync(TestSessions.SignedIn student, Guid quizId) =>
        await ReadAsync<StudentQuizAttemptResponse>(await StartRawAsync(student, quizId));

    private Task<HttpResponseMessage> SubmitRawAsync(TestSessions.SignedIn student, Guid attemptId, List<QuizAnswerInput> answers) =>
        Api.SendAsync(HttpMethod.Post, $"{Mine}/quiz-attempts/{attemptId}/submit", student, new SubmitQuizAttemptRequest(answers), language: _kit.DefaultLanguage);

    /// <summary>The correct option ids of the published (or newest) versions of the questions.</summary>
    private static HashSet<Guid> Keys(params ContentItemDetailResponse[] questions) =>
        questions.SelectMany(question => question.Versions.SelectMany(version => version.Question?.Options ?? []))
            .Where(option => option.IsCorrect).Select(option => option.Id).ToHashSet();

    /// <summary>A new version of the question with option 1 as the key instead of option 0, published.</summary>
    private async Task<ContentItemDetailResponse> CorrectAsync(TestSessions.SignedIn author, TestSessions.SignedIn reviewer, ContentItemDetailResponse question)
    {
        var current = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Get, $"/api/v1/content/items/{question.Item.Id}", author));
        var copied = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, $"/api/v1/content/items/{question.Item.Id}/versions", author,
            new CreateContentVersionRequest(AssessmentTestKit.Version(current, 1).Id, current.Item.Version)), HttpStatusCode.Created);
        var v2 = AssessmentTestKit.Version(copied, 2);
        var saved = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Put, $"/api/v1/content/questions/{question.Item.Id}/versions/{v2.Id}", author,
            _kit.SaveRequest(v2.Version, current.Item.Title!, correct: [1], optionCount: 4)));
        return await _kit.ActAsync(reviewer, await _kit.ActAsync(author, saved, null, "submit", 2), null, "approve-and-publish", 2);
    }
}

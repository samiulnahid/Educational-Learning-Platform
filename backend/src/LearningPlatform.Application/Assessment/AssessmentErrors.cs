using LearningPlatform.Application.Common.Results;

namespace LearningPlatform.Application.Assessment;

/// <summary>The stable error codes of the assessment module (<c>assessment.&lt;entity&gt;.&lt;reason&gt;</c>), localized in the API resources.</summary>
public static class AssessmentErrorCodes
{
    public const string QuizNotFound = "assessment.quiz.not_found";
    public const string QuizNotEditable = "assessment.quiz.not_editable";
    public const string QuizInvalidTransition = "assessment.quiz.invalid_transition";
    public const string QuizVersionConflict = "assessment.quiz.version_conflict";
    public const string QuizNotEnoughQuestions = "assessment.quiz.not_enough_questions";
    public const string QuizTitleRequiredLanguage = "assessment.quiz.title_required_language";
    public const string QuizArchived = "assessment.quiz.archived";
    public const string QuizPreviewNotPublished = "assessment.quiz.preview_not_published";
    public const string QuizAuthorOnly = "assessment.quiz.author_only";
    public const string QuizSelfPublishForbidden = "assessment.quiz.self_publish_forbidden";
    public const string AttemptNotFound = "assessment.attempt.not_found";
    public const string AttemptAlreadySubmitted = "assessment.attempt.already_submitted";
    public const string AttemptInvalidAnswer = "assessment.attempt.invalid_answer";
    public const string AttemptQuestionsChanged = "assessment.attempt.questions_changed";

    // L6.1 tests.
    public const string TestNotFound = "assessment.test.not_found";
    public const string TestNotEditable = "assessment.test.not_editable";
    public const string TestInvalidTransition = "assessment.test.invalid_transition";
    public const string TestVersionConflict = "assessment.test.version_conflict";
    public const string TestTitleRequiredLanguage = "assessment.test.title_required_language";
    public const string TestArchived = "assessment.test.archived";
    public const string TestPreviewNotPublished = "assessment.test.preview_not_published";
    public const string TestAuthorOnly = "assessment.test.author_only";
    public const string TestSelfPublishForbidden = "assessment.test.self_publish_forbidden";
    public const string TestQuestionInvalid = "assessment.test.question_invalid";
    public const string TestQuestionUnavailable = "assessment.test.question_unavailable";
    public const string TestQuestionNotReserved = "assessment.test.question_not_reserved";
    public const string TestWindowPassed = "assessment.test.window_passed";
    public const string TestHasAttempts = "assessment.test.has_attempts";
    public const string TestNotOpen = "assessment.test.not_open";
    public const string TestClosed = "assessment.test.closed";
    public const string TestAttemptLimitReached = "assessment.test.attempt_limit_reached";
    public const string TestQuestionsChanged = "assessment.test.questions_changed";
    public const string TestAttemptNotFound = "assessment.test_attempt.not_found";
    public const string TestAttemptFinished = "assessment.test_attempt.finished";
    public const string TestAttemptInvalidAnswer = "assessment.test_attempt.invalid_answer";
    public const string ReservationNotAQuestion = "assessment.reservation.not_a_question";
    public const string ReservationInUse = "assessment.reservation.in_use";

    // L6.3 CQ answering, grading and the release of results.
    public const string TestAttemptInvalidCqAnswer = "assessment.test_attempt.invalid_cq_answer";
    public const string GradingAttemptNotFinished = "assessment.grading.attempt_not_finished";
    public const string GradingNoCq = "assessment.grading.no_cq";
    public const string GradingAlreadyAssigned = "assessment.grading.already_assigned";
    public const string GradingNotAssigned = "assessment.grading.not_assigned";
    public const string GradingOwnCq = "assessment.grading.own_cq";
    public const string GradingReleased = "assessment.grading.released";
    public const string GradingInvalidGrade = "assessment.grading.invalid_grade";
    public const string TestReleaseNotNeeded = "assessment.test.release_not_needed";
    public const string TestReleaseWindowOpen = "assessment.test.release_window_open";
    public const string TestReleaseUngraded = "assessment.test.release_ungraded";
    public const string TestAlreadyReleased = "assessment.test.already_released";

    // L8a revision practice.
    public const string RevisionNoQuestions = "assessment.revision.no_questions";
    public const string RevisionNotFound = "assessment.revision.not_found";
    public const string RevisionAlreadySubmitted = "assessment.revision.already_submitted";
    public const string RevisionInvalidAnswer = "assessment.revision.invalid_answer";
    public const string RevisionQuestionsChanged = "assessment.revision.questions_changed";
}

/// <summary>The expected failures of the assessment module; the messages are English fallbacks of the localized texts.</summary>
public static class AssessmentErrors
{
    public static readonly Error QuizNotFound = Error.NotFound(AssessmentErrorCodes.QuizNotFound, "The quiz was not found.");
    public static readonly Error QuizNotEditable = Error.BusinessRule(AssessmentErrorCodes.QuizNotEditable, "Only a Draft quiz can be changed. Unpublish it first.");
    public static readonly Error QuizInvalidTransition = Error.BusinessRule(AssessmentErrorCodes.QuizInvalidTransition, "This action is not possible in the quiz's current state.");
    public static readonly Error QuizVersionConflict = Error.Conflict(AssessmentErrorCodes.QuizVersionConflict, "The quiz was changed by someone else. Reload it and try again.");
    public static readonly Error QuizNotEnoughQuestions = Error.BusinessRule(AssessmentErrorCodes.QuizNotEnoughQuestions, "Not enough published questions match the quiz's rules.");
    public static readonly Error QuizTitleRequiredLanguage = Error.BusinessRule(AssessmentErrorCodes.QuizTitleRequiredLanguage, "The quiz needs a title in the platform default language.");
    public static readonly Error QuizArchived = Error.BusinessRule(AssessmentErrorCodes.QuizArchived, "The quiz is archived.");
    public static readonly Error QuizPreviewNotPublished = Error.BusinessRule(AssessmentErrorCodes.QuizPreviewNotPublished, "Only a published quiz can be a free preview.");
    public static readonly Error QuizAuthorOnly = Error.Forbidden(AssessmentErrorCodes.QuizAuthorOnly, "Only the quiz's author can edit its Draft.");
    public static readonly Error QuizSelfPublishForbidden = Error.BusinessRule(AssessmentErrorCodes.QuizSelfPublishForbidden, "An author cannot publish their own quiz. Another administrator must review and publish it.");
    public static readonly Error AttemptNotFound = Error.NotFound(AssessmentErrorCodes.AttemptNotFound, "The quiz attempt was not found.");
    public static readonly Error AttemptAlreadySubmitted = Error.Conflict(AssessmentErrorCodes.AttemptAlreadySubmitted, "This attempt has already been submitted.");
    public static readonly Error AttemptInvalidAnswer = Error.Validation(AssessmentErrorCodes.AttemptInvalidAnswer, "An answer names a question or an option that is not part of this attempt.");
    public static readonly Error AttemptQuestionsChanged = Error.Conflict(AssessmentErrorCodes.AttemptQuestionsChanged, "The quiz's questions changed while the attempt was starting. Try again.");

    public static readonly Error TestNotFound = Error.NotFound(AssessmentErrorCodes.TestNotFound, "The test was not found.");
    public static readonly Error TestNotEditable = Error.BusinessRule(AssessmentErrorCodes.TestNotEditable, "Only a Draft test can be changed. Unpublish it first.");
    public static readonly Error TestInvalidTransition = Error.BusinessRule(AssessmentErrorCodes.TestInvalidTransition, "This action is not possible in the test's current state.");
    public static readonly Error TestVersionConflict = Error.Conflict(AssessmentErrorCodes.TestVersionConflict, "The test was changed by someone else. Reload it and try again.");
    public static readonly Error TestTitleRequiredLanguage = Error.BusinessRule(AssessmentErrorCodes.TestTitleRequiredLanguage, "The test needs a title in the platform default language.");
    public static readonly Error TestArchived = Error.BusinessRule(AssessmentErrorCodes.TestArchived, "The test is archived.");
    public static readonly Error TestPreviewNotPublished = Error.BusinessRule(AssessmentErrorCodes.TestPreviewNotPublished, "Only a published test can be a free preview.");
    public static readonly Error TestAuthorOnly = Error.Forbidden(AssessmentErrorCodes.TestAuthorOnly, "Only the test's author can edit its Draft.");
    public static readonly Error TestSelfPublishForbidden = Error.BusinessRule(AssessmentErrorCodes.TestSelfPublishForbidden, "An author cannot publish their own test. Another administrator must review and publish it.");
    public static readonly Error TestQuestionInvalid = Error.BusinessRule(AssessmentErrorCodes.TestQuestionInvalid, "Every question of a test must be an active MCQ or CQ question of the test's class.");
    public static readonly Error TestQuestionUnavailable = Error.BusinessRule(AssessmentErrorCodes.TestQuestionUnavailable, "A question of the test has no published version visible at or below the test's academic item.");
    public static readonly Error TestQuestionNotReserved = Error.BusinessRule(AssessmentErrorCodes.TestQuestionNotReserved, "Every question of a test must be reserved for tests before it is published.");
    public static readonly Error TestWindowPassed = Error.BusinessRule(AssessmentErrorCodes.TestWindowPassed, "The test's availability window has already closed. Change the schedule first.");
    public static readonly Error TestHasAttempts = Error.BusinessRule(AssessmentErrorCodes.TestHasAttempts, "Students have already taken this test, so it cannot return to Draft. Archive it instead.");
    public static readonly Error TestNotOpen = Error.BusinessRule(AssessmentErrorCodes.TestNotOpen, "This test has not opened yet.");
    public static readonly Error TestClosed = Error.BusinessRule(AssessmentErrorCodes.TestClosed, "This test has closed.");
    public static readonly Error TestAttemptLimitReached = Error.BusinessRule(AssessmentErrorCodes.TestAttemptLimitReached, "You have used every attempt allowed for this test.");
    public static readonly Error TestQuestionsChanged = Error.Conflict(AssessmentErrorCodes.TestQuestionsChanged, "A question of this test was withdrawn or corrected, so the test cannot be started now.");
    public static readonly Error TestAttemptNotFound = Error.NotFound(AssessmentErrorCodes.TestAttemptNotFound, "The test attempt was not found.");
    public static readonly Error TestAttemptFinished = Error.Conflict(AssessmentErrorCodes.TestAttemptFinished, "This attempt has already finished.");
    public static readonly Error TestAttemptInvalidAnswer = Error.Validation(AssessmentErrorCodes.TestAttemptInvalidAnswer, "The answer names a question or an option that is not part of this attempt.");
    public static readonly Error ReservationNotAQuestion = Error.BusinessRule(AssessmentErrorCodes.ReservationNotAQuestion, "Only MCQ questions can be reserved for tests.");
    public static readonly Error ReservationInUse = Error.BusinessRule(AssessmentErrorCodes.ReservationInUse, "The question is used by a published test whose window has not closed, so it stays reserved.");
    public static readonly Error TestAttemptInvalidCqAnswer = Error.Validation(AssessmentErrorCodes.TestAttemptInvalidCqAnswer, "The answer names a part that is not part of this attempt, or it is longer than 5,000 characters.");
    public static readonly Error GradingAttemptNotFinished = Error.BusinessRule(AssessmentErrorCodes.GradingAttemptNotFinished, "The attempt is still in progress, so it cannot be graded yet.");
    public static readonly Error GradingNoCq = Error.BusinessRule(AssessmentErrorCodes.GradingNoCq, "The attempt has no CQ answers to grade.");
    public static readonly Error GradingAlreadyAssigned = Error.Conflict(AssessmentErrorCodes.GradingAlreadyAssigned, "Another grader is assigned to this attempt.");
    public static readonly Error GradingNotAssigned = Error.Forbidden(AssessmentErrorCodes.GradingNotAssigned, "Only the attempt's assigned grader can see and grade its answers.");
    public static readonly Error GradingOwnCq = Error.BusinessRule(AssessmentErrorCodes.GradingOwnCq, "You wrote a CQ of this attempt, so you cannot grade it.");
    public static readonly Error GradingReleased = Error.BusinessRule(AssessmentErrorCodes.GradingReleased, "The test's results are released, so its grades are final.");
    public static readonly Error GradingInvalidGrade = Error.Validation(AssessmentErrorCodes.GradingInvalidGrade, "The marks must be a whole number from 0 to the part's marks, and the comment at most 2,000 characters.");
    public static readonly Error TestReleaseNotNeeded = Error.BusinessRule(AssessmentErrorCodes.TestReleaseNotNeeded, "This test has no CQs: its results are released automatically when its window closes.");
    public static readonly Error TestReleaseWindowOpen = Error.BusinessRule(AssessmentErrorCodes.TestReleaseWindowOpen, "The results can be released only after the test's window has closed.");
    public static readonly Error TestReleaseUngraded = Error.BusinessRule(AssessmentErrorCodes.TestReleaseUngraded, "Every CQ answer must be graded before the results are released.");
    public static readonly Error TestAlreadyReleased = Error.Conflict(AssessmentErrorCodes.TestAlreadyReleased, "The test's results are already released.");

    // L8a revision practice.
    public static readonly Error RevisionNoQuestions = Error.BusinessRule(AssessmentErrorCodes.RevisionNoQuestions, "There are no open mistakes to practise in this class now.");
    public static readonly Error RevisionNotFound = Error.NotFound(AssessmentErrorCodes.RevisionNotFound, "The revision attempt was not found.");
    public static readonly Error RevisionAlreadySubmitted = Error.Conflict(AssessmentErrorCodes.RevisionAlreadySubmitted, "This revision attempt has already been submitted.");
    public static readonly Error RevisionInvalidAnswer = Error.Validation(AssessmentErrorCodes.RevisionInvalidAnswer, "An answer names a question or an option that is not part of this revision attempt.");
    public static readonly Error RevisionQuestionsChanged = Error.Conflict(AssessmentErrorCodes.RevisionQuestionsChanged, "A question changed while the revision was starting. Try again.");
}

/// <summary>The audit actions and entity types of the assessment module (one event per admin change, same transaction).</summary>
public static class AssessmentAuditEvents
{
    public const string EntityQuiz = "quiz";

    public const string QuizCreated = "assessment.quiz_created";
    public const string QuizUpdated = "assessment.quiz_updated";
    public const string QuizPublished = "assessment.quiz_published";
    public const string QuizUnpublished = "assessment.quiz_unpublished";
    public const string QuizArchived = "assessment.quiz_archived";
    public const string QuizPreviewSet = "assessment.quiz_preview_set";
    public const string QuizPreviewCleared = "assessment.quiz_preview_cleared";

    // L6.1 tests: the admin lifecycle, question reservations and the Student's attempts (ids and counts only, never answers).
    public const string EntityTest = "test";
    public const string EntityTestAttempt = "test_attempt";
    public const string EntityQuestionReservation = "question_reservation";

    public const string TestCreated = "assessment.test_created";
    public const string TestUpdated = "assessment.test_updated";
    public const string TestPublished = "assessment.test_published";
    public const string TestUnpublished = "assessment.test_unpublished";
    public const string TestArchived = "assessment.test_archived";
    public const string TestPreviewSet = "assessment.test_preview_set";
    public const string TestPreviewCleared = "assessment.test_preview_cleared";
    public const string QuestionReserved = "assessment.question_reserved";
    public const string QuestionReleased = "assessment.question_released";
    public const string TestAttemptStarted = "assessment.test_attempt_started";
    public const string TestAttemptSubmitted = "assessment.test_attempt_submitted";
    public const string TestAttemptExpired = "assessment.test_attempt_expired";

    // L6.3 grading (blind; marks and counts only, never answer or comment text) and the explicit release.
    public const string TestAttemptGraderAssigned = "assessment.test_attempt_grader_assigned";
    public const string TestAttemptGraderUnassigned = "assessment.test_attempt_grader_unassigned";
    public const string CqPartGraded = "assessment.cq_part_graded";
    public const string TestResultsReleased = "assessment.test_results_released";
}

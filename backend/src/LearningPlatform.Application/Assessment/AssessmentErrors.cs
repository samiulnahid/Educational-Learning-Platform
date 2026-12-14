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
}

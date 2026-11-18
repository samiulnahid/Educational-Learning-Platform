using LearningPlatform.Application.Common.Results;
using LearningPlatform.Contracts.Common;

namespace LearningPlatform.Application.Academic;

/// <summary>Stable error codes of the academic module (<c>&lt;module&gt;.&lt;entity&gt;.&lt;reason&gt;</c>, L1-B §14).</summary>
public static class AcademicErrorCodes
{
    public const string ClassNotFound = "academic.class.not_found";
    public const string EditionNotFound = "academic.edition.not_found";
    public const string EditionNotActive = "academic.edition.not_active";
    public const string SubjectNotFound = "academic.subject.not_found";
    public const string ChapterNotFound = "academic.chapter.not_found";
    public const string TopicNotFound = "academic.topic.not_found";
    public const string SubtopicNotFound = "academic.subtopic.not_found";
    public const string NodeParentArchived = "academic.node.parent_archived";
    public const string SubjectCodeTaken = "academic.subject.code_taken";
    public const string SubjectGroupsNotAllowed = "academic.subject.groups_not_allowed";
    public const string NodeVersionConflict = "academic.node.version_conflict";
    public const string NodeInvalidTransition = "academic.node.invalid_transition";
    public const string NodeTranslationRequired = "academic.node.translation_required";
    public const string NodeArchivedReadOnly = "academic.node.archived_read_only";
    public const string NodeHasChildren = "academic.node.has_children";
    public const string NodePreviouslyPublished = "academic.node.previously_published";
    public const string NodeReferenced = "academic.node.referenced";
    public const string NodeChildLimitReached = "academic.node.child_limit_reached";
    public const string TranslationNotFound = "academic.translation.not_found";
    public const string TranslationRequiredLanguage = "academic.translation.required_language";
    public const string ReorderSiblingsMismatch = "academic.reorder.siblings_mismatch";

    /// <summary>Every code above (the bn/en <c>ErrorMessages</c> resources hold a title and detail for each).</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        ClassNotFound, EditionNotFound, EditionNotActive, SubjectNotFound, ChapterNotFound, TopicNotFound, SubtopicNotFound,
        NodeParentArchived, SubjectCodeTaken, SubjectGroupsNotAllowed,
        NodeVersionConflict, NodeInvalidTransition, NodeTranslationRequired, NodeArchivedReadOnly, NodeHasChildren,
        NodePreviouslyPublished, NodeReferenced, NodeChildLimitReached, TranslationNotFound, TranslationRequiredLanguage,
        ReorderSiblingsMismatch,
    ];
}

/// <summary>The expected failures of the academic use cases. Messages are technical English; the API localizes by code.</summary>
public static class AcademicErrors
{
    public static readonly Error ClassNotFound = Error.NotFound(AcademicErrorCodes.ClassNotFound, "The class was not found.");
    public static readonly Error EditionNotFound = Error.NotFound(AcademicErrorCodes.EditionNotFound, "The curriculum edition was not found.");
    public static readonly Error EditionNotActive = Error.BusinessRule(AcademicErrorCodes.EditionNotActive, "The curriculum edition is retired.");
    public static readonly Error SubjectNotFound = Error.NotFound(AcademicErrorCodes.SubjectNotFound, "The subject was not found.");
    public static readonly Error ChapterNotFound = Error.NotFound(AcademicErrorCodes.ChapterNotFound, "The chapter was not found.");
    public static readonly Error TopicNotFound = Error.NotFound(AcademicErrorCodes.TopicNotFound, "The topic was not found.");
    public static readonly Error SubtopicNotFound = Error.NotFound(AcademicErrorCodes.SubtopicNotFound, "The subtopic was not found.");
    public static readonly Error ParentArchived = Error.BusinessRule(AcademicErrorCodes.NodeParentArchived, "The item above is archived.");
    public static readonly Error SubjectCodeTaken = Error.Conflict(AcademicErrorCodes.SubjectCodeTaken, "Another subject of this class and edition has this code.");
    public static readonly Error SubjectGroupsNotAllowed = Error.BusinessRule(AcademicErrorCodes.SubjectGroupsNotAllowed, "Subject groups exist only for Classes 9 to 12.");
    public static readonly Error VersionConflict = Error.Conflict(AcademicErrorCodes.NodeVersionConflict, "The item was changed by someone else.");
    public static readonly Error InvalidTransition = Error.BusinessRule(AcademicErrorCodes.NodeInvalidTransition, "This status change is not allowed for the item's current status.");
    public static readonly Error TranslationRequired = Error.BusinessRule(AcademicErrorCodes.NodeTranslationRequired, "A required translation is missing.");
    public static readonly Error ArchivedReadOnly = Error.BusinessRule(AcademicErrorCodes.NodeArchivedReadOnly, "An archived item cannot be changed.");
    public static readonly Error HasChildren = Error.BusinessRule(AcademicErrorCodes.NodeHasChildren, "The item still has items below it.");
    public static readonly Error PreviouslyPublished = Error.BusinessRule(AcademicErrorCodes.NodePreviouslyPublished, "An item that was ever published cannot be deleted; archive it instead.");
    public static readonly Error Referenced = Error.BusinessRule(AcademicErrorCodes.NodeReferenced, "Learning content refers to the item.");
    public static readonly Error ChildLimitReached = Error.BusinessRule(AcademicErrorCodes.NodeChildLimitReached, "The list already holds the maximum number of items.");
    public static readonly Error TranslationNotFound = Error.NotFound(AcademicErrorCodes.TranslationNotFound, "The translation was not found.");
    public static readonly Error TranslationRequiredLanguage = Error.BusinessRule(AcademicErrorCodes.TranslationRequiredLanguage, "This translation is required while the item is published.");
    public static readonly Error SiblingsMismatch = Error.Conflict(AcademicErrorCodes.ReorderSiblingsMismatch, "The list changed; reload it and reorder again.");

    /// <summary>
    /// Defence in depth only: the API validates the route language first (<c>AcademicLanguageRouteValidator</c>, the
    /// standard <c>validation.failed</c> shape with an <c>errors</c> map). A direct caller of a handler gets this.
    /// </summary>
    public static readonly Error LanguageNotEnabled = Error.Validation(ErrorCodes.ValidationFailed, "The language is not enabled.");

    /// <summary>The not-found error of a level (also for an item outside the caller's class scope).</summary>
    public static Error NotFound(Domain.Academic.AcademicNodeKind kind) => kind switch
    {
        Domain.Academic.AcademicNodeKind.Subject => SubjectNotFound,
        Domain.Academic.AcademicNodeKind.Chapter => ChapterNotFound,
        Domain.Academic.AcademicNodeKind.Topic => TopicNotFound,
        _ => SubtopicNotFound,
    };

    /// <summary>Archiving a published item also needs <c>academic.publish</c> (L1-B §7).</summary>
    public static readonly Error PublishPermissionRequired = Error.Forbidden(ErrorCodes.Forbidden, "Archiving a published item also needs the publish permission.");
}

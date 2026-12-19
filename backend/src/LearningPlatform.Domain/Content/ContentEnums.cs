namespace LearningPlatform.Domain.Content;

/// <summary>The L1 level a content item is anchored to (C0, owner decision C3). Stored as text.</summary>
public enum ContentAnchorKind
{
    Class,
    Subject,
    Chapter,
    Topic,
    Subtopic,
}

/// <summary>
/// The content types. Stored as text. <see cref="TextNote"/> (C0): a title and a Markdown body. <see cref="McqQuestion"/>
/// (L4): a multiple-choice question; its translations carry a short admin label (title) and the question stem (body), and
/// its options, answer key, explanations, difficulty and tags belong to the version (content.question_* tables). Students
/// never read a question as a lesson: only through a quiz attempt (L5), never with its key before submitting.
/// <see cref="CqQuestion"/> (L6.2): a creative question; its translations carry the admin label (title) and the stem
/// (body), and its 1–10 sub-questions with marks, prompts, model answers and marking guides belong to the version
/// (content.cq_* tables; difficulty and tags in content.question_details). Students never read it in L6.2.
/// <see cref="Video"/> (L3.1, owner decisions D1 and D2, 2026-12-18): a video lesson on a Topic or Subtopic only; its
/// translations carry the title and a description (body), and the version links one provider video
/// (content.version_videos → content.videos) that must be <see cref="VideoStatus.Ready"/> before it is submitted or
/// published. Students never play it in L3.1.
/// </summary>
public enum ContentType
{
    TextNote,
    McqQuestion,
    CqQuestion,
    Video,
}

/// <summary>
/// L2.1 (owner decision A, 2026-12-17): what a lesson (a <see cref="ContentType.TextNote"/> version) is, from a fixed
/// list. Stored as text on the version, so a change is made in a Draft and goes through review like the text; a new
/// version starts with its source's kind; content from before L2.1 is <see cref="Note"/>. Questions have no kind.
/// </summary>
public enum TextNoteKind
{
    Note,
    Overview,
    LearningObjectives,
    Explanation,
    Definition,
    Formula,
    FormulaSheet,
    Example,
    Application,
    CommonMistakes,
    StepByStep,
}

/// <summary>The difficulty of a question (L4). Stored as text.</summary>
public enum QuestionDifficulty
{
    Easy,
    Medium,
    Hard,
}

/// <summary>An item is Active until it is archived; archiving is final (C5). Stored as text.</summary>
public enum ContentItemStatus
{
    Active,
    Archived,
}

/// <summary>
/// The state of one content version (content-governance.md §1, C0 design). Stored as text. A version is never deleted
/// (OB-39). <see cref="Retracted"/>, <see cref="RevisionRequested"/>, <see cref="Withdrawn"/> and <see cref="Archived"/>
/// are final for the version: further changes are a new version (G7, C2).
/// </summary>
public enum ContentVersionState
{
    Draft,
    Submitted,
    Retracted,
    RevisionRequested,
    Published,
    Superseded,
    Withdrawn,
    Archived,
}

/// <summary>A review decision (append-only, <c>content.version_decisions</c>). Stored as text.</summary>
public enum ContentDecisionKind
{
    Approved,
    RevisionRequested,
    Restored,
}

/// <summary>The stable, language-neutral withdrawal reason categories (owner decision 3). Stored as text.</summary>
public enum WithdrawalReasonCategory
{
    FactualError,
    Inappropriate,
    Copyright,
    Other,
}

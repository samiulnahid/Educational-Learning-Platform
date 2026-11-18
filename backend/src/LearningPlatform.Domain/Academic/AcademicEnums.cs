namespace LearningPlatform.Domain.Academic;

/// <summary>
/// The lifecycle of an academic structure item (L1-B §6). Stored as text. <see cref="Draft"/> must stay the CLR
/// default (0): it is also the column's database default.
/// </summary>
public enum NodeStatus
{
    Draft = 0,
    Published = 1,
    Archived = 2,
}

/// <summary>The four levels below a class (L1-B §2).</summary>
public enum AcademicNodeKind
{
    Subject,
    Chapter,
    Topic,
    Subtopic,
}

/// <summary>
/// The NCTB subject groups of Classes 9–12 (decision B2). Stored as text in <c>academic.subject_groups</c>. A subject
/// without any group is common to every group of its class.
/// </summary>
public enum SubjectGroup
{
    Science,
    BusinessStudies,
    Humanities,
}

/// <summary>
/// The curriculum stream of an edition. Only the NCTB Bangla Version exists (decision 5); the NCTB English Version is
/// a future, separately approved extension (a reviewed migration widens the database check).
/// </summary>
public enum EditionStream
{
    BanglaVersion,
}

/// <summary>Whether new academic structure may be written under an edition.</summary>
public enum EditionStatus
{
    Active,
    Retired,
}

namespace LearningPlatform.Domain.Academic;

/// <summary>
/// One of the fixed classes 5–12 (decision 3; <c>academic.classes</c>). Reference data seeded by migration with fixed
/// ids (<see cref="AcademicReferenceData"/>): classes are never created, renamed or deleted, and they do not depend on a
/// curriculum edition. This is the canonical class: S4 references it for class assignment (security-zone D4); no other
/// module defines a class. Its name is an interface label by grade, not stored text.
/// </summary>
public sealed class Class
{
    public const short MinGrade = 5;
    public const short MaxGrade = 12;

    /// <summary>The first grade with subject groups (Science, Business Studies, Humanities; decision B2).</summary>
    public const short FirstGroupGrade = 9;

    private Class()
    {
    }

    public Class(Guid id, short grade)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("A class needs a fixed id.", nameof(id));
        }

        if (grade is < MinGrade or > MaxGrade)
        {
            throw new ArgumentOutOfRangeException(nameof(grade), grade, "Only classes 5 to 12 exist.");
        }

        Id = id;
        Grade = grade;
    }

    public Guid Id { get; private set; }

    public short Grade { get; private set; }

    /// <summary>Whether subjects of this class may belong to subject groups (Classes 9–12 only).</summary>
    public bool SupportsGroups => Grade >= FirstGroupGrade;
}

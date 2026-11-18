using System.Text.RegularExpressions;

namespace LearningPlatform.Domain.Academic;

/// <summary>
/// A subject of one class in one curriculum edition (<c>academic.subjects</c>). The edition and the class never change.
/// Optional subject groups (<c>academic.subject_groups</c>, decision B2) are allowed only for Classes 9–12; no group
/// means the subject is common to every group of its class. The code is unique per edition and class among
/// non-deleted subjects (database index).
/// </summary>
public sealed partial class Subject : AcademicNode
{
    public const int CodeMaxLength = 30;

    /// <summary>The database check on <c>code</c> uses the same pattern.</summary>
    public const string CodePattern = "^[A-Z0-9][A-Z0-9-]{0,29}$";

    private readonly List<SubjectGroupAssignment> _groups = [];
    private readonly List<SubjectTranslation> _translations = [];

    private Subject()
    {
    }

    public Subject(CurriculumEdition edition, Class schoolClass, string code, int displayOrder, IEnumerable<SubjectGroup> groups)
        : base(displayOrder)
    {
        ArgumentNullException.ThrowIfNull(edition);
        ArgumentNullException.ThrowIfNull(schoolClass);
        if (!edition.IsActive)
        {
            throw new InvalidOperationException("Subjects cannot be added to a retired edition.");
        }

        EditionId = edition.Id;
        ClassId = schoolClass.Id;
        Code = ValidCode(code);
        ReplaceGroups(schoolClass, groups);
    }

    public override AcademicNodeKind Kind => AcademicNodeKind.Subject;

    public Guid EditionId { get; private set; }

    public Guid ClassId { get; private set; }

    public string Code { get; private set; } = null!;

    public IReadOnlyCollection<SubjectGroupAssignment> Groups => _groups;

    public IReadOnlyCollection<SubjectTranslation> Translations => _translations;

    /// <summary>Whether <paramref name="code"/> (after upper-casing) is a valid subject code.</summary>
    public static bool IsValidCode(string? code) => code is not null && CodeRegex().IsMatch(code.Trim().ToUpperInvariant());

    public void ChangeCode(string code)
    {
        EnsureEditable();
        Code = ValidCode(code);
    }

    /// <summary>
    /// Replaces the groups; <paramref name="schoolClass"/> must be this subject's class. Groups that stay keep their
    /// rows; new groups get new rows. Returns the removed assignments, which the caller's persistence deletes
    /// explicitly (see <see cref="AcademicNode"/>).
    /// </summary>
    public IReadOnlyList<SubjectGroupAssignment> SetGroups(Class schoolClass, IEnumerable<SubjectGroup> groups)
    {
        EnsureEditable();
        return ReplaceGroups(schoolClass, groups);
    }

    public SubjectTranslation SetTranslation(string languageCode, string name, string? description) =>
        SetTranslation(_translations, languageCode, name, description, () => new SubjectTranslation(Id, languageCode, name, description));

    /// <summary>Removes and returns the translation (the caller deletes it explicitly); <c>null</c> when there is none.</summary>
    public SubjectTranslation? RemoveTranslation(string languageCode) => RemoveTranslation(_translations, languageCode);

    public override IReadOnlyCollection<AcademicTranslation> GetTranslations() => _translations;

    public override AcademicTranslation SetContentTranslation(string languageCode, string name, string? description) =>
        SetTranslation(languageCode, name, description);

    public override AcademicTranslation? RemoveContentTranslation(string languageCode) => RemoveTranslation(languageCode);

    private IReadOnlyList<SubjectGroupAssignment> ReplaceGroups(Class schoolClass, IEnumerable<SubjectGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(schoolClass);
        ArgumentNullException.ThrowIfNull(groups);
        if (schoolClass.Id != ClassId)
        {
            throw new ArgumentException("The class is not this subject's class.", nameof(schoolClass));
        }

        var wanted = groups.Distinct().ToArray();
        if (wanted.Any(group => !Enum.IsDefined(group)))
        {
            throw new ArgumentOutOfRangeException(nameof(groups), "Unknown subject group.");
        }

        if (wanted.Length > 0 && !schoolClass.SupportsGroups)
        {
            throw new InvalidOperationException("Subject groups exist only for Classes 9 to 12.");
        }

        var removed = _groups.Where(assignment => !wanted.Contains(assignment.GroupCode)).ToArray();
        foreach (var assignment in removed)
        {
            _groups.Remove(assignment);
        }

        foreach (var group in wanted.Where(group => _groups.All(assignment => assignment.GroupCode != group)))
        {
            _groups.Add(new SubjectGroupAssignment(Id, group));
        }

        return removed;
    }

    private static string ValidCode(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        var value = code.Trim().ToUpperInvariant();
        return CodeRegex().IsMatch(value)
            ? value
            : throw new ArgumentException("A subject code has 1 to 30 upper-case letters, digits or hyphens, starting with a letter or digit.", nameof(code));
    }

    [GeneratedRegex(CodePattern)]
    private static partial Regex CodeRegex();
}

/// <summary>One group of a subject (<c>academic.subject_groups</c>, primary key (<c>subject_id</c>, <c>group_code</c>)).</summary>
public sealed class SubjectGroupAssignment
{
    public const int GroupCodeMaxLength = 30;

    private SubjectGroupAssignment()
    {
    }

    internal SubjectGroupAssignment(Guid subjectId, SubjectGroup groupCode)
    {
        SubjectId = subjectId;
        GroupCode = groupCode;
    }

    public Guid SubjectId { get; private set; }

    public SubjectGroup GroupCode { get; private set; }
}

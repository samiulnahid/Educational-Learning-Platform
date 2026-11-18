using System.Text;
using LearningPlatform.Domain.Common;

namespace LearningPlatform.Domain.Academic;

/// <summary>
/// The text of an academic item in one content language (<c>academic.&lt;level&gt;_translations</c>, keyed by the item
/// and <c>language_code</c>; localization §5). Content translation is not interface localization, and an English
/// translation of Bangla Version content is not the NCTB English Version. A translation row is the only academic row
/// that is ever hard-deleted. Text is trimmed and normalized to Unicode NFC; lengths count characters.
/// Not mapped as an EF inheritance hierarchy: each level has its own table.
/// </summary>
public abstract class AcademicTranslation : IAuditable
{
    public const int LanguageCodeMaxLength = 10;
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 2000;

    protected AcademicTranslation()
    {
    }

    protected AcademicTranslation(string languageCode, string name, string? description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(languageCode);
        if (languageCode.Length > LanguageCodeMaxLength)
        {
            throw new ArgumentException("The language code is too long.", nameof(languageCode));
        }

        LanguageCode = languageCode;
        Name = ValidName(name);
        Description = ValidDescription(description);
    }

    public string LanguageCode { get; private set; } = null!;

    public string Name { get; private set; } = null!;

    public string? Description { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset? UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    /// <summary>Optimistic concurrency token: PostgreSQL's <c>xmin</c>, never written by the application.</summary>
    public uint Version { get; private set; }

    /// <summary>Replaces the text; <c>false</c> when nothing changed.</summary>
    public bool Update(string name, string? description)
    {
        var newName = ValidName(name);
        var newDescription = ValidDescription(description);
        if (newName == Name && newDescription == Description)
        {
            return false;
        }

        Name = newName;
        Description = newDescription;
        return true;
    }

    public void MarkCreated(DateTimeOffset at, Guid? by)
    {
        CreatedAt = at;
        CreatedBy = by;
    }

    public void MarkUpdated(DateTimeOffset at, Guid? by)
    {
        UpdatedAt = at;
        UpdatedBy = by;
    }

    private static string ValidName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var value = name.Trim().Normalize(NormalizationForm.FormC);
        if (value.Length == 0 || value.Length > NameMaxLength)
        {
            throw new ArgumentException($"A name has 1 to {NameMaxLength} characters.", nameof(name));
        }

        return value;
    }

    private static string? ValidDescription(string? description)
    {
        var value = description?.Trim().Normalize(NormalizationForm.FormC);
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return value.Length <= DescriptionMaxLength
            ? value
            : throw new ArgumentException($"A description has at most {DescriptionMaxLength} characters.", nameof(description));
    }
}

public sealed class SubjectTranslation : AcademicTranslation
{
    private SubjectTranslation()
    {
    }

    internal SubjectTranslation(Guid subjectId, string languageCode, string name, string? description)
        : base(languageCode, name, description)
    {
        SubjectId = subjectId;
    }

    public Guid SubjectId { get; private set; }
}

public sealed class ChapterTranslation : AcademicTranslation
{
    private ChapterTranslation()
    {
    }

    internal ChapterTranslation(Guid chapterId, string languageCode, string name, string? description)
        : base(languageCode, name, description)
    {
        ChapterId = chapterId;
    }

    public Guid ChapterId { get; private set; }
}

public sealed class TopicTranslation : AcademicTranslation
{
    private TopicTranslation()
    {
    }

    internal TopicTranslation(Guid topicId, string languageCode, string name, string? description)
        : base(languageCode, name, description)
    {
        TopicId = topicId;
    }

    public Guid TopicId { get; private set; }
}

public sealed class SubtopicTranslation : AcademicTranslation
{
    private SubtopicTranslation()
    {
    }

    internal SubtopicTranslation(Guid subtopicId, string languageCode, string name, string? description)
        : base(languageCode, name, description)
    {
        SubtopicId = subtopicId;
    }

    public Guid SubtopicId { get; private set; }
}

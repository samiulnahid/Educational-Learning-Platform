namespace LearningPlatform.Domain.Academic;

/// <summary>A chapter of a subject (<c>academic.chapters</c>); its edition and class come from the subject.</summary>
public sealed class Chapter : AcademicNode
{
    private readonly List<ChapterTranslation> _translations = [];

    private Chapter()
    {
    }

    public Chapter(Guid subjectId, int displayOrder)
        : base(displayOrder)
    {
        SubjectId = subjectId != Guid.Empty ? subjectId : throw new ArgumentException("A chapter belongs to a subject.", nameof(subjectId));
    }

    public override AcademicNodeKind Kind => AcademicNodeKind.Chapter;

    public Guid SubjectId { get; private set; }

    public IReadOnlyCollection<ChapterTranslation> Translations => _translations;

    public ChapterTranslation SetTranslation(string languageCode, string name, string? description) =>
        SetTranslation(_translations, languageCode, name, description, () => new ChapterTranslation(Id, languageCode, name, description));

    /// <summary>Removes and returns the translation (the caller deletes it explicitly); <c>null</c> when there is none.</summary>
    public ChapterTranslation? RemoveTranslation(string languageCode) => RemoveTranslation(_translations, languageCode);

    public override IReadOnlyCollection<AcademicTranslation> GetTranslations() => _translations;

    public override AcademicTranslation SetContentTranslation(string languageCode, string name, string? description) =>
        SetTranslation(languageCode, name, description);

    public override AcademicTranslation? RemoveContentTranslation(string languageCode) => RemoveTranslation(languageCode);
}

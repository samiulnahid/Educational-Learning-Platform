namespace LearningPlatform.Domain.Academic;

/// <summary>A topic of a chapter (<c>academic.topics</c>).</summary>
public sealed class Topic : AcademicNode
{
    private readonly List<TopicTranslation> _translations = [];

    private Topic()
    {
    }

    public Topic(Guid chapterId, int displayOrder)
        : base(displayOrder)
    {
        ChapterId = chapterId != Guid.Empty ? chapterId : throw new ArgumentException("A topic belongs to a chapter.", nameof(chapterId));
    }

    public override AcademicNodeKind Kind => AcademicNodeKind.Topic;

    public Guid ChapterId { get; private set; }

    public IReadOnlyCollection<TopicTranslation> Translations => _translations;

    public TopicTranslation SetTranslation(string languageCode, string name, string? description) =>
        SetTranslation(_translations, languageCode, name, description, () => new TopicTranslation(Id, languageCode, name, description));

    /// <summary>Removes and returns the translation (the caller deletes it explicitly); <c>null</c> when there is none.</summary>
    public TopicTranslation? RemoveTranslation(string languageCode) => RemoveTranslation(_translations, languageCode);

    public override IReadOnlyCollection<AcademicTranslation> GetTranslations() => _translations;

    public override AcademicTranslation SetContentTranslation(string languageCode, string name, string? description) =>
        SetTranslation(languageCode, name, description);

    public override AcademicTranslation? RemoveContentTranslation(string languageCode) => RemoveTranslation(languageCode);
}

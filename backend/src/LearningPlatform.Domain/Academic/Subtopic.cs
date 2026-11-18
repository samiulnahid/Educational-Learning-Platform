namespace LearningPlatform.Domain.Academic;

/// <summary>An optional subtopic of a topic (<c>academic.subtopics</c>), the deepest level.</summary>
public sealed class Subtopic : AcademicNode
{
    private readonly List<SubtopicTranslation> _translations = [];

    private Subtopic()
    {
    }

    public Subtopic(Guid topicId, int displayOrder)
        : base(displayOrder)
    {
        TopicId = topicId != Guid.Empty ? topicId : throw new ArgumentException("A subtopic belongs to a topic.", nameof(topicId));
    }

    public override AcademicNodeKind Kind => AcademicNodeKind.Subtopic;

    public Guid TopicId { get; private set; }

    public IReadOnlyCollection<SubtopicTranslation> Translations => _translations;

    public SubtopicTranslation SetTranslation(string languageCode, string name, string? description) =>
        SetTranslation(_translations, languageCode, name, description, () => new SubtopicTranslation(Id, languageCode, name, description));

    /// <summary>Removes and returns the translation (the caller deletes it explicitly); <c>null</c> when there is none.</summary>
    public SubtopicTranslation? RemoveTranslation(string languageCode) => RemoveTranslation(_translations, languageCode);

    public override IReadOnlyCollection<AcademicTranslation> GetTranslations() => _translations;

    public override AcademicTranslation SetContentTranslation(string languageCode, string name, string? description) =>
        SetTranslation(languageCode, name, description);

    public override AcademicTranslation? RemoveContentTranslation(string languageCode) => RemoveTranslation(languageCode);
}

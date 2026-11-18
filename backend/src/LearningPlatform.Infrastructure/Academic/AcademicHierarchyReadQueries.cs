using LearningPlatform.Application.Academic;
using LearningPlatform.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Academic;

/// <summary>
/// The reads of chapters, topics and subtopics (L1.2b): no tracking, projected, nothing cached. Translations are read
/// only through their (soft-delete filtered) items, never on their own (L1.1a).
/// </summary>
internal sealed partial class AcademicReadQueries
{
    public async Task<IReadOnlyList<ChainItem>?> GetChainAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default)
    {
        var chain = new List<ChainItem>();
        AcademicNodeKind? currentKind = kind;
        var currentId = id;
        while (currentKind is { } level)
        {
            var step = await StepAsync(level, currentId, cancellationToken);
            if (step is null)
            {
                return null;
            }

            chain.Insert(0, step.Value.Item);
            currentKind = AcademicHierarchy.ParentOf(level);
            currentId = step.Value.ParentId;
        }

        // Class, edition and its primary language come from the subject (the first item) for every item of the path.
        var subject = chain[0];
        return chain.Select(item => item with { ClassId = subject.ClassId, EditionId = subject.EditionId, EditionPrimaryLanguage = subject.EditionPrimaryLanguage }).ToArray();
    }

    public async Task<(IReadOnlyList<NodeRow> Items, int TotalCount)> ListChildrenAsync(NodeListCriteria criteria, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        switch (criteria.ChildKind)
        {
            case AcademicNodeKind.Chapter:
            {
                var query = Filter(db.Set<Chapter>().AsNoTracking().Where(node => node.SubjectId == criteria.ParentId), criteria);
                if (criteria.MissingLanguage is { } language)
                {
                    query = query.Where(node => !node.Translations.Any(translation => translation.LanguageCode == language));
                }

                return (await ChapterRows(Page(query, criteria)).ToListAsync(cancellationToken), await query.CountAsync(cancellationToken));
            }

            case AcademicNodeKind.Topic:
            {
                var query = Filter(db.Set<Topic>().AsNoTracking().Where(node => node.ChapterId == criteria.ParentId), criteria);
                if (criteria.MissingLanguage is { } language)
                {
                    query = query.Where(node => !node.Translations.Any(translation => translation.LanguageCode == language));
                }

                return (await TopicRows(Page(query, criteria)).ToListAsync(cancellationToken), await query.CountAsync(cancellationToken));
            }

            case AcademicNodeKind.Subtopic:
            {
                var query = Filter(db.Set<Subtopic>().AsNoTracking().Where(node => node.TopicId == criteria.ParentId), criteria);
                if (criteria.MissingLanguage is { } language)
                {
                    query = query.Where(node => !node.Translations.Any(translation => translation.LanguageCode == language));
                }

                return (await SubtopicRows(Page(query, criteria)).ToListAsync(cancellationToken), await query.CountAsync(cancellationToken));
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(criteria), criteria.ChildKind, "Subjects use ListSubjectsAsync.");
        }
    }

    public async Task<NodeRow?> GetNodeRowAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default) =>
        kind switch
        {
            AcademicNodeKind.Chapter => await ChapterRows(db.Set<Chapter>().AsNoTracking().Where(node => node.Id == id)).SingleOrDefaultAsync(cancellationToken),
            AcademicNodeKind.Topic => await TopicRows(db.Set<Topic>().AsNoTracking().Where(node => node.Id == id)).SingleOrDefaultAsync(cancellationToken),
            AcademicNodeKind.Subtopic => await SubtopicRows(db.Set<Subtopic>().AsNoTracking().Where(node => node.Id == id)).SingleOrDefaultAsync(cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Subjects use GetSubjectAsync."),
        };

    private static IQueryable<T> Filter<T>(IQueryable<T> query, NodeListCriteria criteria)
        where T : AcademicNode =>
        criteria.Status is { } status ? query.Where(node => node.Status == status) : query;

    /// <summary>Display order with the id as tie-break, then the page (before the projection).</summary>
    private static IQueryable<T> Page<T>(IQueryable<T> query, NodeListCriteria criteria)
        where T : AcademicNode =>
        query.OrderBy(node => node.DisplayOrder).ThenBy(node => node.Id)
            .Skip((criteria.Page - 1) * criteria.PageSize).Take(criteria.PageSize);

    private IQueryable<NodeRow> ChapterRows(IQueryable<Chapter> chapters) =>
        chapters.Select(node => new NodeRow(
            node.Id, AcademicNodeKind.Chapter, node.SubjectId, node.DisplayOrder, node.Status,
            node.Translations.Select(translation => new TranslationRow(translation.LanguageCode, translation.Name, translation.Description, translation.Version)).ToList(),
            db.Set<Topic>().Count(child => child.ChapterId == node.Id),
            node.Version, node.CreatedAt, node.UpdatedAt, node.PublishedAt, node.FirstPublishedAt))
            .AsSplitQuery();

    private IQueryable<NodeRow> TopicRows(IQueryable<Topic> topics) =>
        topics.Select(node => new NodeRow(
            node.Id, AcademicNodeKind.Topic, node.ChapterId, node.DisplayOrder, node.Status,
            node.Translations.Select(translation => new TranslationRow(translation.LanguageCode, translation.Name, translation.Description, translation.Version)).ToList(),
            db.Set<Subtopic>().Count(child => child.TopicId == node.Id),
            node.Version, node.CreatedAt, node.UpdatedAt, node.PublishedAt, node.FirstPublishedAt))
            .AsSplitQuery();

    private static IQueryable<NodeRow> SubtopicRows(IQueryable<Subtopic> subtopics) =>
        subtopics.Select(node => new NodeRow(
            node.Id, AcademicNodeKind.Subtopic, node.TopicId, node.DisplayOrder, node.Status,
            node.Translations.Select(translation => new TranslationRow(translation.LanguageCode, translation.Name, translation.Description, translation.Version)).ToList(),
            0,
            node.Version, node.CreatedAt, node.UpdatedAt, node.PublishedAt, node.FirstPublishedAt))
            .AsSplitQuery();

    /// <summary>One item of a path and its parent's id (a subject: its own class and edition).</summary>
    private async Task<(ChainItem Item, Guid ParentId)?> StepAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case AcademicNodeKind.Subject:
            {
                var subject = await db.Set<Subject>().AsNoTracking().Where(node => node.Id == id)
                    .Select(node => new ChainItem(
                        AcademicNodeKind.Subject, node.Id, node.ClassId, node.EditionId,
                        db.Set<CurriculumEdition>().Where(edition => edition.Id == node.EditionId).Select(edition => edition.PrimaryLanguageCode).First(),
                        node.Status,
                        node.Translations.Select(translation => new TranslationRow(translation.LanguageCode, translation.Name, null, translation.Version)).ToList()))
                    .SingleOrDefaultAsync(cancellationToken);
                return subject is null ? null : (subject, Guid.Empty);
            }

            case AcademicNodeKind.Chapter:
            {
                var chapter = await db.Set<Chapter>().AsNoTracking().Where(node => node.Id == id)
                    .Select(node => new
                    {
                        node.SubjectId,
                        node.Status,
                        Translations = node.Translations.Select(translation => new TranslationRow(translation.LanguageCode, translation.Name, null, translation.Version)).ToList(),
                    })
                    .SingleOrDefaultAsync(cancellationToken);
                return chapter is null ? null : (new ChainItem(kind, id, Guid.Empty, Guid.Empty, string.Empty, chapter.Status, chapter.Translations), chapter.SubjectId);
            }

            case AcademicNodeKind.Topic:
            {
                var topic = await db.Set<Topic>().AsNoTracking().Where(node => node.Id == id)
                    .Select(node => new
                    {
                        node.ChapterId,
                        node.Status,
                        Translations = node.Translations.Select(translation => new TranslationRow(translation.LanguageCode, translation.Name, null, translation.Version)).ToList(),
                    })
                    .SingleOrDefaultAsync(cancellationToken);
                return topic is null ? null : (new ChainItem(kind, id, Guid.Empty, Guid.Empty, string.Empty, topic.Status, topic.Translations), topic.ChapterId);
            }

            default:
            {
                var subtopic = await db.Set<Subtopic>().AsNoTracking().Where(node => node.Id == id)
                    .Select(node => new
                    {
                        node.TopicId,
                        node.Status,
                        Translations = node.Translations.Select(translation => new TranslationRow(translation.LanguageCode, translation.Name, null, translation.Version)).ToList(),
                    })
                    .SingleOrDefaultAsync(cancellationToken);
                return subtopic is null ? null : (new ChainItem(kind, id, Guid.Empty, Guid.Empty, string.Empty, subtopic.Status, subtopic.Translations), subtopic.TopicId);
            }
        }
    }
}

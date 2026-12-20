using LearningPlatform.Application.Academic;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Academic;

/// <summary>
/// EF Core implementation of <see cref="IAcademicTreeReader"/> (C.1a): no tracking, projected, nothing cached. Every
/// query carries the whole visibility chain in SQL: the approved classes, Published (the soft-delete filter of the
/// academic nodes applies in every subquery), an Active edition and a translation in the Student fallback chain, for
/// the item and each ancestor. Lists are paged in SQL; subtopics are capped per topic and in total.
/// </summary>
internal sealed class AcademicTreeReader(AppDbContext db) : IAcademicTreeReader, IVisibleClassTreeReader
{
    public async Task<IReadOnlyList<VisibleTreeSubject>> GetVisibleTreeAsync(
        Guid classId, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages,
        CancellationToken cancellationToken = default)
    {
        var requested = Languages(languages);
        var subjects = await ProjectSubjects(
                VisibleSubjects(approvedClassIds, requested).Where(subject => subject.ClassId == classId)
                    .OrderBy(subject => subject.DisplayOrder).ThenBy(subject => subject.Id), requested)
            .ToListAsync(cancellationToken);
        if (subjects.Count == 0)
        {
            return [];
        }

        // One read per level. A node's texts are filtered to its subject's chain (requested + edition primary language)
        // in memory: a node without a translation in that chain is not visible, and neither is anything below it.
        var subjectIds = subjects.Select(subject => subject.Id).ToArray();
        var anyWanted = subjects.SelectMany(subject => Wanted(requested, subject.EditionPrimaryLanguage)).Distinct(StringComparer.Ordinal).ToArray();
        var chapters = await db.Set<Chapter>().AsNoTracking()
            .Where(chapter => subjectIds.Contains(chapter.SubjectId) && chapter.Status == NodeStatus.Published)
            .OrderBy(chapter => chapter.DisplayOrder).ThenBy(chapter => chapter.Id)
            .Select(chapter => new TreeNode(chapter.Id, chapter.SubjectId, chapter.Translations
                .Where(translation => anyWanted.Contains(translation.LanguageCode))
                .Select(translation => new VisibleText(translation.LanguageCode, translation.Name, translation.Description)).ToList()))
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        var chapterIds = chapters.Select(chapter => chapter.Id).ToArray();
        var topics = await db.Set<Topic>().AsNoTracking()
            .Where(topic => chapterIds.Contains(topic.ChapterId) && topic.Status == NodeStatus.Published)
            .OrderBy(topic => topic.DisplayOrder).ThenBy(topic => topic.Id)
            .Select(topic => new TreeNode(topic.Id, topic.ChapterId, topic.Translations
                .Where(translation => anyWanted.Contains(translation.LanguageCode))
                .Select(translation => new VisibleText(translation.LanguageCode, translation.Name, translation.Description)).ToList()))
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        var topicIds = topics.Select(topic => topic.Id).ToArray();
        var subtopics = await db.Set<Subtopic>().AsNoTracking()
            .Where(subtopic => topicIds.Contains(subtopic.TopicId) && subtopic.Status == NodeStatus.Published)
            .OrderBy(subtopic => subtopic.DisplayOrder).ThenBy(subtopic => subtopic.Id)
            .Select(subtopic => new
            {
                subtopic.Id,
                subtopic.TopicId,
                Languages = subtopic.Translations.Where(translation => anyWanted.Contains(translation.LanguageCode)).Select(translation => translation.LanguageCode).ToList(),
            })
            .ToListAsync(cancellationToken);

        var chaptersBySubject = chapters.ToLookup(chapter => chapter.ParentId);
        var topicsByChapter = topics.ToLookup(topic => topic.ParentId);
        var subtopicsByTopic = subtopics.ToLookup(subtopic => subtopic.TopicId);
        return subjects.Select(subject =>
        {
            var wanted = Wanted(requested, subject.EditionPrimaryLanguage);
            IReadOnlyList<VisibleText> Shown(IReadOnlyList<VisibleText> texts) =>
                texts.Where(text => wanted.Contains(text.LanguageCode, StringComparer.Ordinal)).ToArray();
            return new VisibleTreeSubject(
                subject.Id,
                subject.EditionPrimaryLanguage,
                subject.Texts,
                chaptersBySubject[subject.Id]
                    .Select(chapter => (Node: chapter, Texts: Shown(chapter.Texts)))
                    .Where(chapter => chapter.Texts.Count > 0)
                    .Select(chapter => new VisibleTreeChapter(
                        chapter.Node.Id,
                        chapter.Texts,
                        topicsByChapter[chapter.Node.Id]
                            .Select(topic => (Node: topic, Texts: Shown(topic.Texts)))
                            .Where(topic => topic.Texts.Count > 0)
                            .Select(topic => new VisibleTreeTopic(
                                topic.Node.Id,
                                topic.Texts,
                                subtopicsByTopic[topic.Node.Id]
                                    .Where(subtopic => subtopic.Languages.Any(language => wanted.Contains(language, StringComparer.Ordinal)))
                                    .Select(subtopic => subtopic.Id)
                                    .ToArray()))
                            .ToArray()))
                    .ToArray());
        }).ToArray();
    }

    public async Task<(IReadOnlyList<VisibleSubjectRow> Items, int TotalCount)> ListVisibleSubjectsAsync(
        Guid classId, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages, int page, int pageSize,
        CancellationToken cancellationToken = default)
    {
        var requested = Languages(languages);
        var query = VisibleSubjects(approvedClassIds, requested).Where(subject => subject.ClassId == classId);
        var total = await query.CountAsync(cancellationToken);
        var items = await ProjectSubjects(
                query.OrderBy(subject => subject.DisplayOrder).ThenBy(subject => subject.Id).Skip((page - 1) * pageSize).Take(pageSize), requested)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<VisibleSubjectRow?> GetVisibleSubjectAsync(
        Guid subjectId, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages,
        CancellationToken cancellationToken = default)
    {
        var requested = Languages(languages);
        return ProjectSubjects(VisibleSubjects(approvedClassIds, requested).Where(subject => subject.Id == subjectId), requested)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<(IReadOnlyList<VisibleNodeRow> Items, int TotalCount)> ListVisibleChaptersAsync(
        VisibleSubjectRow subject, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages, int page, int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subject);
        var requested = Languages(languages);
        var wanted = Wanted(requested, subject.EditionPrimaryLanguage);
        var query = VisibleChapters(VisibleSubjects(approvedClassIds, requested).Where(candidate => candidate.Id == subject.Id), wanted);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(chapter => chapter.DisplayOrder).ThenBy(chapter => chapter.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(chapter => new VisibleNodeRow(
                chapter.Id,
                chapter.Translations
                    .Where(translation => wanted.Contains(translation.LanguageCode))
                    .Select(translation => new VisibleText(translation.LanguageCode, translation.Name, translation.Description))
                    .ToList()))
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<VisibleChapterRow?> GetVisibleChapterAsync(
        Guid chapterId, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages,
        CancellationToken cancellationToken = default)
    {
        var requested = Languages(languages);
        var subjects = VisibleSubjects(approvedClassIds, requested);
        var subjectId = await db.Set<Chapter>().AsNoTracking()
            .Where(chapter => chapter.Id == chapterId && chapter.Status == NodeStatus.Published && subjects.Any(subject => subject.Id == chapter.SubjectId))
            .Select(chapter => (Guid?)chapter.SubjectId)
            .SingleOrDefaultAsync(cancellationToken);
        if (subjectId is not { } parent
            || await GetVisibleSubjectAsync(parent, approvedClassIds, requested, cancellationToken) is not { } subject)
        {
            return null;
        }

        var wanted = Wanted(requested, subject.EditionPrimaryLanguage);
        var texts = await db.Set<Chapter>().AsNoTracking()
            .Where(chapter => chapter.Id == chapterId)
            .SelectMany(chapter => chapter.Translations.Where(translation => wanted.Contains(translation.LanguageCode)))
            .Select(translation => new VisibleText(translation.LanguageCode, translation.Name, translation.Description))
            .ToListAsync(cancellationToken);
        return texts.Count == 0 ? null : new VisibleChapterRow(chapterId, texts, subject);
    }

    public async Task<(IReadOnlyList<VisibleTopicRow> Items, int TotalCount)> ListVisibleTopicsAsync(
        VisibleChapterRow chapter, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages, int page, int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chapter);
        var requested = Languages(languages);
        var wanted = Wanted(requested, chapter.Subject.EditionPrimaryLanguage);
        var chapters = VisibleChapters(VisibleSubjects(approvedClassIds, requested), wanted).Where(candidate => candidate.Id == chapter.Id);
        var query = db.Set<Topic>().AsNoTracking()
            .Where(topic => topic.ChapterId == chapter.Id
                && topic.Status == NodeStatus.Published
                && topic.Translations.Any(translation => wanted.Contains(translation.LanguageCode))
                && chapters.Any());
        var total = await query.CountAsync(cancellationToken);
        var topics = await query
            .OrderBy(topic => topic.DisplayOrder).ThenBy(topic => topic.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(topic => new
            {
                topic.Id,
                Texts = topic.Translations
                    .Where(translation => wanted.Contains(translation.LanguageCode))
                    .Select(translation => new VisibleText(translation.LanguageCode, translation.Name, translation.Description))
                    .ToList(),
            })
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        if (topics.Count == 0)
        {
            return ([], total);
        }

        // Only the subtopics of this page's (visible) topics, capped in SQL at the per-topic limit times the page size.
        var topicIds = topics.Select(topic => topic.Id).ToArray();
        var subtopics = await db.Set<Subtopic>().AsNoTracking()
            .Where(subtopic => topicIds.Contains(subtopic.TopicId)
                && subtopic.Status == NodeStatus.Published
                && subtopic.Translations.Any(translation => wanted.Contains(translation.LanguageCode)))
            .OrderBy(subtopic => subtopic.TopicId).ThenBy(subtopic => subtopic.DisplayOrder).ThenBy(subtopic => subtopic.Id)
            .Take(topicIds.Length * IAcademicTreeReader.MaxSubtopicsPerTopic)
            .Select(subtopic => new
            {
                subtopic.Id,
                subtopic.TopicId,
                Texts = subtopic.Translations
                    .Where(translation => wanted.Contains(translation.LanguageCode))
                    .Select(translation => new VisibleText(translation.LanguageCode, translation.Name, translation.Description))
                    .ToList(),
            })
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        var byTopic = subtopics.ToLookup(subtopic => subtopic.TopicId);
        return (topics.Select(topic => new VisibleTopicRow(
                topic.Id,
                topic.Texts,
                byTopic[topic.Id].Take(IAcademicTreeReader.MaxSubtopicsPerTopic).Select(subtopic => new VisibleNodeRow(subtopic.Id, subtopic.Texts)).ToArray()))
            .ToArray(), total);
    }

    /// <summary>A chapter or topic of the tree read: its parent and its texts in any subject's chain.</summary>
    private sealed record TreeNode(Guid Id, Guid ParentId, List<VisibleText> Texts);

    private static string[] Languages(IReadOnlyCollection<string> languages)
    {
        ArgumentNullException.ThrowIfNull(languages);
        return languages.ToArray();
    }

    private static string[] Wanted(string[] requested, string editionPrimaryLanguage) =>
        requested.Append(editionPrimaryLanguage).Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>
    /// Published, not deleted subjects of an Active edition in the approved classes, with a translation in the requested
    /// languages or their edition's primary language.
    /// </summary>
    private IQueryable<Subject> VisibleSubjects(IReadOnlyCollection<Guid> approvedClassIds, string[] requested)
    {
        ArgumentNullException.ThrowIfNull(approvedClassIds);
        var approved = approvedClassIds.ToArray();
        return db.Set<Subject>().AsNoTracking()
            .Where(subject => approved.Contains(subject.ClassId)
                && subject.Status == NodeStatus.Published
                && db.Set<CurriculumEdition>().Any(edition => edition.Id == subject.EditionId && edition.Status == EditionStatus.Active)
                && subject.Translations.Any(translation => requested.Contains(translation.LanguageCode)
                    || db.Set<CurriculumEdition>().Any(edition => edition.Id == subject.EditionId && edition.PrimaryLanguageCode == translation.LanguageCode)));
    }

    /// <summary>Published, not deleted chapters of the given visible subjects, with a translation in <paramref name="wanted"/>.</summary>
    private IQueryable<Chapter> VisibleChapters(IQueryable<Subject> subjects, string[] wanted) =>
        db.Set<Chapter>().AsNoTracking()
            .Where(chapter => chapter.Status == NodeStatus.Published
                && chapter.Translations.Any(translation => wanted.Contains(translation.LanguageCode))
                && subjects.Any(subject => subject.Id == chapter.SubjectId));

    private IQueryable<VisibleSubjectRow> ProjectSubjects(IQueryable<Subject> subjects, string[] requested) =>
        subjects
            .Select(subject => new VisibleSubjectRow(
                subject.Id,
                subject.ClassId,
                db.Set<CurriculumEdition>().Where(edition => edition.Id == subject.EditionId).Select(edition => edition.PrimaryLanguageCode).First(),
                subject.Groups.OrderBy(assignment => assignment.GroupCode).Select(assignment => assignment.GroupCode).ToList(),
                subject.Translations
                    .Where(translation => requested.Contains(translation.LanguageCode)
                        || db.Set<CurriculumEdition>().Any(edition => edition.Id == subject.EditionId && edition.PrimaryLanguageCode == translation.LanguageCode))
                    .Select(translation => new VisibleText(translation.LanguageCode, translation.Name, translation.Description))
                    .ToList()))
            .AsSplitQuery();
}

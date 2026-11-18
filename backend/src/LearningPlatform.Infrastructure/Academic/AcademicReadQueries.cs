using LearningPlatform.Application.Academic;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Academic;

/// <summary>
/// EF Core implementation of <see cref="IAcademicReadQueries"/>: no tracking, projected, nothing cached (B4). The
/// translations and groups are read only through their (soft-delete filtered) subject, never on their own (L1.1a).
/// </summary>
internal sealed partial class AcademicReadQueries(AppDbContext db) : IAcademicReadQueries
{
    public async Task<(IReadOnlyList<CurriculumEdition> Items, int TotalCount)> ListEditionsAsync(int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = db.Set<CurriculumEdition>().AsNoTracking();
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderBy(edition => edition.Code)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<(IReadOnlyList<ClassRow> Items, int TotalCount)> ListClassesAsync(
        ClassScopeFilter scope, Guid? editionId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var classes = db.Set<Class>().AsNoTracking();
        if (!scope.AllClasses)
        {
            var ids = scope.ClassIds.ToArray();
            classes = classes.Where(schoolClass => ids.Contains(schoolClass.Id));
        }

        var subjects = db.Set<Subject>().AsNoTracking().Where(subject => editionId == null || subject.EditionId == editionId);
        var total = await classes.CountAsync(cancellationToken);
        var items = await classes
            .OrderBy(schoolClass => schoolClass.Grade)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(schoolClass => new ClassRow(
                schoolClass.Id,
                schoolClass.Grade,
                subjects.Count(subject => subject.ClassId == schoolClass.Id && subject.Status == NodeStatus.Draft),
                subjects.Count(subject => subject.ClassId == schoolClass.Id && subject.Status == NodeStatus.Published),
                subjects.Count(subject => subject.ClassId == schoolClass.Id && subject.Status == NodeStatus.Archived)))
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<(IReadOnlyList<SubjectRow> Items, int TotalCount)> ListSubjectsAsync(SubjectListCriteria criteria, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var query = db.Set<Subject>().AsNoTracking().Where(subject => subject.ClassId == criteria.ClassId);
        if (criteria.EditionId is { } editionId)
        {
            query = query.Where(subject => subject.EditionId == editionId);
        }

        if (criteria.Status is { } status)
        {
            query = query.Where(subject => subject.Status == status);
        }

        if (criteria.Group is { } group)
        {
            query = query.Where(subject => subject.Groups.Any(assignment => assignment.GroupCode == group));
        }

        if (criteria.MissingLanguage is { } language)
        {
            query = query.Where(subject => !subject.Translations.Any(translation => translation.LanguageCode == language));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await Project(query
                .OrderBy(subject => subject.DisplayOrder)
                .ThenBy(subject => subject.Id)
                .Skip((criteria.Page - 1) * criteria.PageSize)
                .Take(criteria.PageSize))
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<SubjectRow?> GetSubjectAsync(Guid subjectId, CancellationToken cancellationToken = default) =>
        Project(db.Set<Subject>().AsNoTracking().Where(subject => subject.Id == subjectId)).SingleOrDefaultAsync(cancellationToken);

    private IQueryable<SubjectRow> Project(IQueryable<Subject> subjects) =>
        subjects
            .Select(subject => new SubjectRow(
                subject.Id,
                subject.ClassId,
                subject.EditionId,
                db.Set<CurriculumEdition>().Where(edition => edition.Id == subject.EditionId).Select(edition => edition.PrimaryLanguageCode).First(),
                subject.Code,
                subject.DisplayOrder,
                subject.Status,
                subject.Groups.Select(assignment => assignment.GroupCode).ToList(),
                subject.Translations
                    .Select(translation => new TranslationRow(translation.LanguageCode, translation.Name, translation.Description, translation.Version))
                    .ToList(),
                db.Set<Chapter>().Count(chapter => chapter.SubjectId == subject.Id),
                subject.Version,
                subject.CreatedAt,
                subject.UpdatedAt,
                subject.PublishedAt,
                subject.FirstPublishedAt))
            .AsSplitQuery();
}

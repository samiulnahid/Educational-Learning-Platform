using LearningPlatform.Application.Academic;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Academic;

/// <summary>
/// EF Core implementation of <see cref="IAcademicNodeRepository"/> (L1.2a: subjects). Changes are only staged; they are
/// saved with the audit event when the <c>ITransactionRunner</c> transaction commits. The soft-delete query filters
/// hide deleted items from every query here.
/// </summary>
internal sealed class AcademicNodeRepository(AppDbContext db) : IAcademicNodeRepository
{
    public async Task<bool> LockClassAsync(Guid classId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();

        // The class's lock is the lock of its whole academic structure (subjects, chapters, topics, subtopics) and of its
        // content: concurrent writes of one class wait here until this transaction ends; other classes are not blocked.
        // It conflicts only with itself, never with the KEY SHARE lock that inserting a row referencing the class by
        // foreign key takes (S4's class assignments, new subjects), so those are never held up by an academic write
        // (L1.2b, review L1). An advisory lock (M1, D2: the API has no UPDATE on academic.classes; the former FOR NO KEY
        // UPDATE needed it). Classes are never deleted, so the existence check after it stays true until the commit.
        await AdvisoryLocks.LockClassAsync(db, classId, cancellationToken);
        return await db.Set<Class>().AnyAsync(schoolClass => schoolClass.Id == classId, cancellationToken);
    }

    public Task<Class?> GetClassAsync(Guid classId, CancellationToken cancellationToken = default) =>
        db.Set<Class>().AsNoTracking().SingleOrDefaultAsync(schoolClass => schoolClass.Id == classId, cancellationToken);

    public Task<CurriculumEdition?> GetEditionAsync(Guid editionId, CancellationToken cancellationToken = default) =>
        db.Set<CurriculumEdition>().AsNoTracking().SingleOrDefaultAsync(edition => edition.Id == editionId, cancellationToken);

    public async Task<Guid?> GetSubjectClassIdAsync(Guid subjectId, CancellationToken cancellationToken = default) =>
        await db.Set<Subject>()
            .Where(subject => subject.Id == subjectId)
            .Select(subject => (Guid?)subject.ClassId)
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>Tracked, WITH translations and groups: required before changing either (L1.1a F3).</summary>
    public Task<Subject?> GetSubjectForUpdateAsync(Guid subjectId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        return db.Set<Subject>()
            .Include(subject => subject.Translations)
            .Include(subject => subject.Groups)
            .AsSplitQuery()
            .SingleOrDefaultAsync(subject => subject.Id == subjectId, cancellationToken);
    }

    public async Task<IReadOnlyList<Subject>> GetSubjectsForReorderAsync(Guid classId, Guid editionId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        return await db.Set<Subject>()
            .Where(subject => subject.ClassId == classId && subject.EditionId == editionId)
            .OrderBy(subject => subject.DisplayOrder)
            .ThenBy(subject => subject.Id)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountSubjectsAsync(Guid classId, Guid editionId, CancellationToken cancellationToken = default) =>
        db.Set<Subject>().CountAsync(subject => subject.ClassId == classId && subject.EditionId == editionId, cancellationToken);

    public async Task<int> NextSubjectDisplayOrderAsync(Guid classId, Guid editionId, CancellationToken cancellationToken = default) =>
        (await db.Set<Subject>()
            .Where(subject => subject.ClassId == classId && subject.EditionId == editionId)
            .MaxAsync(subject => (int?)subject.DisplayOrder, cancellationToken) ?? 0) + 1;

    public Task<bool> SubjectCodeExistsAsync(Guid editionId, Guid classId, string code, Guid? excludeSubjectId, CancellationToken cancellationToken = default) =>
        db.Set<Subject>().AnyAsync(
            subject => subject.EditionId == editionId && subject.ClassId == classId && subject.Code == code
                && (excludeSubjectId == null || subject.Id != excludeSubjectId),
            cancellationToken);

    public Task<bool> SubjectHasChildrenAsync(Guid subjectId, CancellationToken cancellationToken = default) =>
        db.Set<Chapter>().AnyAsync(chapter => chapter.SubjectId == subjectId, cancellationToken);

    public void AddSubject(Subject subject)
    {
        RequireTransaction();
        db.Set<Subject>().Add(subject);
    }

    public async Task<NodeLocation?> GetNodeLocationAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default) =>
        kind switch
        {
            AcademicNodeKind.Chapter => await (
                from chapter in db.Set<Chapter>()
                join subject in db.Set<Subject>() on chapter.SubjectId equals subject.Id
                where chapter.Id == id
                select new NodeLocation(subject.ClassId, subject.EditionId, AcademicNodeKind.Subject, chapter.SubjectId))
                .SingleOrDefaultAsync(cancellationToken),
            AcademicNodeKind.Topic => await (
                from topic in db.Set<Topic>()
                join chapter in db.Set<Chapter>() on topic.ChapterId equals chapter.Id
                join subject in db.Set<Subject>() on chapter.SubjectId equals subject.Id
                where topic.Id == id
                select new NodeLocation(subject.ClassId, subject.EditionId, AcademicNodeKind.Chapter, topic.ChapterId))
                .SingleOrDefaultAsync(cancellationToken),
            AcademicNodeKind.Subtopic => await (
                from subtopic in db.Set<Subtopic>()
                join topic in db.Set<Topic>() on subtopic.TopicId equals topic.Id
                join chapter in db.Set<Chapter>() on topic.ChapterId equals chapter.Id
                join subject in db.Set<Subject>() on chapter.SubjectId equals subject.Id
                where subtopic.Id == id
                select new NodeLocation(subject.ClassId, subject.EditionId, AcademicNodeKind.Topic, subtopic.TopicId))
                .SingleOrDefaultAsync(cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Subjects use GetSubjectClassIdAsync."),
        };

    public async Task<AcademicNode?> GetNodeAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default) =>
        kind switch
        {
            AcademicNodeKind.Subject => await db.Set<Subject>().AsNoTracking().SingleOrDefaultAsync(node => node.Id == id, cancellationToken),
            AcademicNodeKind.Chapter => await db.Set<Chapter>().AsNoTracking().SingleOrDefaultAsync(node => node.Id == id, cancellationToken),
            AcademicNodeKind.Topic => await db.Set<Topic>().AsNoTracking().SingleOrDefaultAsync(node => node.Id == id, cancellationToken),
            _ => await db.Set<Subtopic>().AsNoTracking().SingleOrDefaultAsync(node => node.Id == id, cancellationToken),
        };

    /// <summary>Tracked, WITH translations: required before changing them (L1.1a F3).</summary>
    public async Task<AcademicNode?> GetNodeForUpdateAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        return kind switch
        {
            AcademicNodeKind.Chapter => await db.Set<Chapter>().Include(node => node.Translations).SingleOrDefaultAsync(node => node.Id == id, cancellationToken),
            AcademicNodeKind.Topic => await db.Set<Topic>().Include(node => node.Translations).SingleOrDefaultAsync(node => node.Id == id, cancellationToken),
            AcademicNodeKind.Subtopic => await db.Set<Subtopic>().Include(node => node.Translations).SingleOrDefaultAsync(node => node.Id == id, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Subjects use GetSubjectForUpdateAsync."),
        };
    }

    public async Task<IReadOnlyList<AcademicNode>> GetChildrenForReorderAsync(AcademicNodeKind childKind, Guid parentId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        return childKind switch
        {
            AcademicNodeKind.Chapter => await db.Set<Chapter>().Where(node => node.SubjectId == parentId)
                .OrderBy(node => node.DisplayOrder).ThenBy(node => node.Id).ToListAsync(cancellationToken),
            AcademicNodeKind.Topic => await db.Set<Topic>().Where(node => node.ChapterId == parentId)
                .OrderBy(node => node.DisplayOrder).ThenBy(node => node.Id).ToListAsync(cancellationToken),
            AcademicNodeKind.Subtopic => await db.Set<Subtopic>().Where(node => node.TopicId == parentId)
                .OrderBy(node => node.DisplayOrder).ThenBy(node => node.Id).ToListAsync(cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(childKind), childKind, "Subjects use GetSubjectsForReorderAsync."),
        };
    }

    public Task<int> CountChildrenAsync(AcademicNodeKind childKind, Guid parentId, CancellationToken cancellationToken = default) =>
        childKind switch
        {
            AcademicNodeKind.Chapter => db.Set<Chapter>().CountAsync(node => node.SubjectId == parentId, cancellationToken),
            AcademicNodeKind.Topic => db.Set<Topic>().CountAsync(node => node.ChapterId == parentId, cancellationToken),
            AcademicNodeKind.Subtopic => db.Set<Subtopic>().CountAsync(node => node.TopicId == parentId, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(childKind), childKind, "Subjects use CountSubjectsAsync."),
        };

    public async Task<int> NextChildDisplayOrderAsync(AcademicNodeKind childKind, Guid parentId, CancellationToken cancellationToken = default) =>
        (childKind switch
        {
            AcademicNodeKind.Chapter => await db.Set<Chapter>().Where(node => node.SubjectId == parentId).MaxAsync(node => (int?)node.DisplayOrder, cancellationToken),
            AcademicNodeKind.Topic => await db.Set<Topic>().Where(node => node.ChapterId == parentId).MaxAsync(node => (int?)node.DisplayOrder, cancellationToken),
            AcademicNodeKind.Subtopic => await db.Set<Subtopic>().Where(node => node.TopicId == parentId).MaxAsync(node => (int?)node.DisplayOrder, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(childKind), childKind, "Subjects use NextSubjectDisplayOrderAsync."),
        } ?? 0) + 1;

    public Task<bool> HasChildrenAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default) =>
        kind switch
        {
            AcademicNodeKind.Subject => db.Set<Chapter>().AnyAsync(node => node.SubjectId == id, cancellationToken),
            AcademicNodeKind.Chapter => db.Set<Topic>().AnyAsync(node => node.ChapterId == id, cancellationToken),
            AcademicNodeKind.Topic => db.Set<Subtopic>().AnyAsync(node => node.TopicId == id, cancellationToken),
            _ => Task.FromResult(false),
        };

    public async Task<bool> IsSelfOrAncestorArchivedAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default)
    {
        const NodeStatus archived = NodeStatus.Archived;
        return kind switch
        {
            AcademicNodeKind.Subject => await db.Set<Subject>().AnyAsync(subject => subject.Id == id && subject.Status == archived, cancellationToken),
            AcademicNodeKind.Chapter => await (
                from chapter in db.Set<Chapter>()
                join subject in db.Set<Subject>() on chapter.SubjectId equals subject.Id
                where chapter.Id == id && (chapter.Status == archived || subject.Status == archived)
                select chapter.Id).AnyAsync(cancellationToken),
            AcademicNodeKind.Topic => await (
                from topic in db.Set<Topic>()
                join chapter in db.Set<Chapter>() on topic.ChapterId equals chapter.Id
                join subject in db.Set<Subject>() on chapter.SubjectId equals subject.Id
                where topic.Id == id && (topic.Status == archived || chapter.Status == archived || subject.Status == archived)
                select topic.Id).AnyAsync(cancellationToken),
            _ => await (
                from subtopic in db.Set<Subtopic>()
                join topic in db.Set<Topic>() on subtopic.TopicId equals topic.Id
                join chapter in db.Set<Chapter>() on topic.ChapterId equals chapter.Id
                join subject in db.Set<Subject>() on chapter.SubjectId equals subject.Id
                where subtopic.Id == id && (subtopic.Status == archived || topic.Status == archived || chapter.Status == archived || subject.Status == archived)
                select subtopic.Id).AnyAsync(cancellationToken),
        };
    }

    public void AddNode(AcademicNode node)
    {
        RequireTransaction();
        ArgumentNullException.ThrowIfNull(node);
        db.Add(node);
    }

    public void DeleteTranslation(AcademicTranslation translation)
    {
        RequireTransaction();
        ArgumentNullException.ThrowIfNull(translation);
        db.Remove(translation);
    }

    public void DeleteGroupAssignments(IEnumerable<SubjectGroupAssignment> assignments)
    {
        RequireTransaction();
        ArgumentNullException.ThrowIfNull(assignments);
        db.RemoveRange(assignments);
    }

    public void MarkChanged(AcademicNode node)
    {
        RequireTransaction();
        ArgumentNullException.ThrowIfNull(node);

        // Marking the audit columns modified makes EF write the row (the interceptor fills them), with the xmin check.
        var entry = db.Entry(node);
        entry.Property(item => item.UpdatedAt).IsModified = true;
        entry.Property(item => item.UpdatedBy).IsModified = true;
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Academic writes must run inside ITransactionRunner.");
        }
    }
}

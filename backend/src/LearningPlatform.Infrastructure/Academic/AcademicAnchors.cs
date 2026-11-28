using LearningPlatform.Application.Academic;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Academic;

/// <summary>
/// <see cref="IAcademicAnchors"/> over the academic tables (C0). One query per level walks the node up to its subject
/// (and edition) with plain SQL, so the soft-delete rule is explicit: an anchor and all its ancestors must not be
/// deleted. The class lock is the same one every L1 write takes (<see cref="AcademicNodeRepository.LockClassAsync"/>).
/// </summary>
internal sealed class AcademicAnchors(AppDbContext db, IAcademicNodeRepository nodes) : IAcademicAnchors
{
    // The chain of each level up to its subject; every row of it not deleted. {0} is the anchor id.
    private const string SubjectChain =
        "FROM academic.subjects s JOIN academic.curriculum_editions e ON e.id = s.edition_id"
        + " WHERE s.id = {0} AND NOT s.is_deleted";

    private const string ChapterChain =
        "FROM academic.chapters c JOIN academic.subjects s ON s.id = c.subject_id"
        + " JOIN academic.curriculum_editions e ON e.id = s.edition_id"
        + " WHERE c.id = {0} AND NOT c.is_deleted AND NOT s.is_deleted";

    private const string TopicChain =
        "FROM academic.topics t JOIN academic.chapters c ON c.id = t.chapter_id JOIN academic.subjects s ON s.id = c.subject_id"
        + " JOIN academic.curriculum_editions e ON e.id = s.edition_id"
        + " WHERE t.id = {0} AND NOT t.is_deleted AND NOT c.is_deleted AND NOT s.is_deleted";

    private const string SubtopicChain =
        "FROM academic.subtopics st JOIN academic.topics t ON t.id = st.topic_id JOIN academic.chapters c ON c.id = t.chapter_id"
        + " JOIN academic.subjects s ON s.id = c.subject_id JOIN academic.curriculum_editions e ON e.id = s.edition_id"
        + " WHERE st.id = {0} AND NOT st.is_deleted AND NOT t.is_deleted AND NOT c.is_deleted AND NOT s.is_deleted";

    public async Task<AcademicAnchorLocation?> LocateAsync(AcademicNodeKind? kind, Guid id, CancellationToken cancellationToken = default)
    {
        if (kind is null)
        {
            var classes = await db.Database
                .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM academic.classes WHERE id = {id}")
                .ToListAsync(cancellationToken);
            return classes.Count == 1 ? new AcademicAnchorLocation(classes[0], null) : null;
        }

        var row = await QueryAsync(kind.Value, id, cancellationToken);
        return row is null ? null : new AcademicAnchorLocation(row.ClassId, row.EditionId);
    }

    public Task<bool> LockClassAsync(Guid classId, CancellationToken cancellationToken = default) =>
        nodes.LockClassAsync(classId, cancellationToken);

    public async Task<AnchorPublishability> CheckPublishableAsync(AcademicNodeKind? kind, Guid id, CancellationToken cancellationToken = default)
    {
        if (kind is null)
        {
            return await LocateAsync(null, id, cancellationToken) is null ? AnchorPublishability.NotFound : AnchorPublishability.Publishable;
        }

        var row = await QueryAsync(kind.Value, id, cancellationToken);
        if (row is null)
        {
            return AnchorPublishability.NotFound;
        }

        if (!row.Published)
        {
            return AnchorPublishability.NotPublished;
        }

        return row.EditionStatus == nameof(EditionStatus.Active) ? AnchorPublishability.Publishable : AnchorPublishability.EditionNotActive;
    }

    private async Task<AnchorRow?> QueryAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken)
    {
        var (chain, published) = kind switch
        {
            AcademicNodeKind.Subject => (SubjectChain, "s.status = 'Published'"),
            AcademicNodeKind.Chapter => (ChapterChain, "c.status = 'Published' AND s.status = 'Published'"),
            AcademicNodeKind.Topic => (TopicChain, "t.status = 'Published' AND c.status = 'Published' AND s.status = 'Published'"),
            AcademicNodeKind.Subtopic => (SubtopicChain,
                "st.status = 'Published' AND t.status = 'Published' AND c.status = 'Published' AND s.status = 'Published'"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

        // Only constant SQL text is composed; the id is a parameter.
#pragma warning disable EF1002
        var rows = await db.Database
            .SqlQueryRaw<AnchorRow>(
                $"SELECT s.class_id, s.edition_id, ({published}) AS published, e.status AS edition_status {chain}",
                id)
            .ToListAsync(cancellationToken);
#pragma warning restore EF1002
        return rows.Count == 1 ? rows[0] : null;
    }

    /// <summary>The columns use the snake_case naming convention of the model (class_id, edition_id, published, edition_status).</summary>
    private sealed class AnchorRow
    {
        public Guid ClassId { get; init; }

        public Guid EditionId { get; init; }

        public bool Published { get; init; }

        public string EditionStatus { get; init; } = string.Empty;
    }
}

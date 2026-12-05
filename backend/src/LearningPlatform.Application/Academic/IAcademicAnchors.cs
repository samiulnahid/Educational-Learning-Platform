using LearningPlatform.Domain.Academic;

namespace LearningPlatform.Application.Academic;

/// <summary>
/// The academic structure as an anchor for other modules (C0 content governance; modules talk only through Application
/// interfaces). <paramref name="kind"/> <c>null</c> means a Class, which is reference data: it has no lifecycle and no
/// edition, so it only has to exist. Every other anchor is an L1 node that must not be deleted.
/// </summary>
public interface IAcademicAnchors
{
    /// <summary>The class (and, for L1 nodes, the edition) of an existing anchor; <c>null</c> when it does not exist or is deleted.</summary>
    Task<AcademicAnchorLocation?> LocateAsync(AcademicNodeKind? kind, Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// The academic class lock (the same transaction-scoped advisory lock every L1 write takes first;
    /// backend-architecture.md section 8.1.15): writes that depend on the visibility of academic items take it before
    /// any lock of their own (for content, before the item's row lock), so L1 publish, unpublish, archive and delete
    /// of the class and the dependent write run one after another. Inside a transaction only.
    /// </summary>
    Task<bool> LockClassAsync(Guid classId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the anchor may carry published content now: an L1 node and every ancestor Published and not deleted, its
    /// edition Active; a Class only has to exist (C3). Read under <see cref="LockClassAsync"/> to decide on committed state.
    /// </summary>
    Task<AnchorPublishability> CheckPublishableAsync(AcademicNodeKind? kind, Guid id, CancellationToken cancellationToken = default);
}

/// <summary>Where an anchor is: its class, and its edition (L1 nodes only).</summary>
public sealed record AcademicAnchorLocation(Guid ClassId, Guid? EditionId);

/// <summary>The answer of <see cref="IAcademicAnchors.CheckPublishableAsync"/>.</summary>
public enum AnchorPublishability
{
    Publishable,
    NotFound,
    NotPublished,
    EditionNotActive,
}

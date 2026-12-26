using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Student;
using LearningPlatform.Application.Subscription;
using LearningPlatform.Domain.Content;
using LearningPlatform.Domain.StudentTools;

namespace LearningPlatform.Application.StudentTools;

/// <summary>What a Student sees of a bookmark or note target now.</summary>
public enum ToolTargetState
{
    /// <summary>Opens now: an entitlement covers it, or it is a free preview (never a video lesson).</summary>
    Available,

    /// <summary>Visible in an approved class but needs a subscription.</summary>
    Locked,

    /// <summary>Withdrawn, archived, unpublished, below a hidden anchor or outside the approved classes: nothing of it is shown.</summary>
    Unavailable,
}

/// <summary>A target's state with its facts (<c>Row</c> is <c>null</c> when Unavailable: nothing of it may be shown).</summary>
public sealed record ToolTargetView(ToolTargetState State, ToolTargetRow? Row);

/// <summary>
/// L9a: the state of bookmark and note targets for the signed-in Student, with exactly the rules of the pages that open
/// them: the target published (a lesson: Active TextNote or Video with a Published version; a quiz or test: Published), its
/// class approved, its anchor visible now (<see cref="IAcademicAnchors.CheckPublishableAsync"/>, as the C.2, L5 and L6
/// Student reads), then the access of <see cref="StudentContentHandlers"/> (an entitlement, else a free preview; a video
/// lesson is never a preview). A fixed number of reads per kind plus one per distinct anchor and class.
/// </summary>
public sealed class StudentToolTargets(
    IStudentToolTargetReads reads,
    IAcademicAnchors anchors,
    ISubscriptionEntitlements entitlements,
    ICurrentUser currentUser)
{
    public async Task<IReadOnlyDictionary<(BookmarkTargetKind Kind, Guid Id), ToolTargetView>> ResolveAsync(
        IReadOnlyCollection<(BookmarkTargetKind Kind, Guid Id)> targets, IReadOnlySet<Guid> approvedClassIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(approvedClassIds);
        var rows = new Dictionary<(BookmarkTargetKind, Guid), ToolTargetRow>();
        foreach (var kind in Enum.GetValues<BookmarkTargetKind>())
        {
            var ids = targets.Where(target => target.Kind == kind).Select(target => target.Id).Distinct().ToArray();
            if (ids.Length == 0)
            {
                continue;
            }

            var found = kind switch
            {
                BookmarkTargetKind.Lesson => await reads.GetLessonsAsync(ids, cancellationToken),
                BookmarkTargetKind.Quiz => await reads.GetQuizzesAsync(ids, cancellationToken),
                _ => await reads.GetTestsAsync(ids, cancellationToken),
            };
            foreach (var (id, row) in found)
            {
                rows[(kind, id)] = row;
            }
        }

        var visible = new Dictionary<(ContentAnchorKind, Guid), bool>();
        var subscribed = new Dictionary<Guid, bool>();
        var views = new Dictionary<(BookmarkTargetKind, Guid), ToolTargetView>();
        foreach (var target in targets.Distinct())
        {
            if (!rows.TryGetValue(target, out var row) || !approvedClassIds.Contains(row.ClassId))
            {
                views[target] = new ToolTargetView(ToolTargetState.Unavailable, null);
                continue;
            }

            if (!visible.TryGetValue((row.AnchorKind, row.AnchorId), out var isVisible))
            {
                isVisible = await anchors.CheckPublishableAsync(ContentWorkflowPolicy.NodeKindOf(row.AnchorKind), row.AnchorId, cancellationToken)
                    == AnchorPublishability.Publishable;
                visible[(row.AnchorKind, row.AnchorId)] = isVisible;
            }

            if (!isVisible)
            {
                views[target] = new ToolTargetView(ToolTargetState.Unavailable, null);
                continue;
            }

            if (!subscribed.TryGetValue(row.ClassId, out var hasEntitlement))
            {
                hasEntitlement = await entitlements.HasActiveEntitlementAsync(currentUser.UserId ?? Guid.Empty, row.ClassId, cancellationToken);
                subscribed[row.ClassId] = hasEntitlement;
            }

            var access = target.Kind == BookmarkTargetKind.Lesson
                ? StudentContentHandlers.ItemAccessOf(hasEntitlement, row.ContentType ?? ContentType.TextNote, row.IsPreview)
                : StudentContentHandlers.AccessOf(hasEntitlement, row.IsPreview);
            views[target] = new ToolTargetView(access == StudentContentHandlers.AccessLocked ? ToolTargetState.Locked : ToolTargetState.Available, row);
        }

        return views;
    }
}

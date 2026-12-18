using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content.Items;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Order;

/// <summary>
/// L2.1 (owner decision B, 2026-12-17): the authors' order of an anchor's lessons (its Active TextNote items). Reading
/// it needs any content permission; reordering needs <c>content.author</c> (checked by the API and again here). Both
/// need the anchor in the caller's class scope (otherwise 404, like a missing anchor). A reorder is not reviewed; it
/// takes the class lock (G8) and then the lessons' row locks, checks the order token the caller read (409 when anything
/// changed since), requires exactly the lessons the caller may see (422 otherwise), moves them among the positions they
/// already hold (so the lessons the caller cannot see keep theirs) and is audited in the same transaction. Questions
/// keep their positions and are never reordered here; Students see published lessons in this order.
/// </summary>
public sealed class ContentLessonOrderHandlers(
    ITransactionRunner transactions,
    IContentItemRepository items,
    IContentReadQueries queries,
    IAcademicAnchors anchors,
    ContentAccess access,
    ContentItemReads reads,
    IAuditLog auditLog)
{
    /// <summary>The lessons of one anchor the caller may see, first to last, with the order token.</summary>
    public async Task<Result<ContentLessonOrderResponse>> GetAsync(string anchorKind, Guid anchorId, CancellationToken cancellationToken = default)
    {
        if (!access.HasAnyContentPermission)
        {
            return ContentErrors.Forbidden;
        }

        if (await LocateAsync(anchorKind, anchorId, cancellationToken) is not { } located)
        {
            return ContentErrors.AnchorNotFound;
        }

        return await ReadAsync(located.Kind, anchorId, cancellationToken);
    }

    /// <summary>Puts the caller's visible lessons of one anchor in the requested order and answers the new order.</summary>
    public async Task<Result<ContentLessonOrderResponse>> ReorderAsync(
        string anchorKind, Guid anchorId, ReorderContentLessonsRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!access.Has(Permissions.ContentAuthor))
        {
            return ContentErrors.Forbidden;
        }

        if (await LocateAsync(anchorKind, anchorId, cancellationToken) is not { } located)
        {
            return ContentErrors.AnchorNotFound;
        }

        var nodeKind = ContentWorkflowPolicy.NodeKindOf(located.Kind);
        var changed = await transactions.ExecuteWithOutcomeAsync<Result<bool>>(async token =>
        {
            // Class lock first (G8: the order of every content write), then the anchor again on committed state.
            if (!await anchors.LockClassAsync(located.ClassId, token)
                || await anchors.LocateAsync(nodeKind, anchorId, token) is not { } current
                || current.ClassId != located.ClassId)
            {
                return TransactionOutcome<Result<bool>>.Rollback(ContentErrors.AnchorNotFound);
            }

            var viewer = access.Viewer;
            var visible = (await items.LockLessonsAsync(located.Kind, anchorId, token))
                .Where(item => item.Versions.Any(version => ContentWorkflowPolicy.CanSee(version.State, version.WasSubmitted, version.AuthorId, viewer)))
                .OrderBy(item => item.SortOrder)
                .ThenBy(item => item.CreatedAt)
                .ThenBy(item => item.ItemId)
                .ToArray();
            if (!string.Equals(ContentOrderToken.Compute(visible.Select(item => (item.ItemId, item.SortOrder))), request.Version, StringComparison.Ordinal))
            {
                return TransactionOutcome<Result<bool>>.Rollback(ContentErrors.OrderConflict);
            }

            var before = visible.Select(item => item.ItemId).ToArray();
            if (request.ItemIds.Count != before.Length || !request.ItemIds.ToHashSet().SetEquals(before))
            {
                return TransactionOutcome<Result<bool>>.Rollback(ContentErrors.OrderItemsMismatch);
            }

            if (request.ItemIds.SequenceEqual(before))
            {
                // The same order again changes and audits nothing.
                return TransactionOutcome<Result<bool>>.Commit(false);
            }

            var positions = Slots(visible.Select(item => item.SortOrder));
            var currentPositions = visible.ToDictionary(item => item.ItemId, item => item.SortOrder);
            for (var index = 0; index < request.ItemIds.Count; index++)
            {
                var itemId = request.ItemIds[index];
                if (currentPositions[itemId] != positions[index])
                {
                    await items.SetSortOrderAsync(itemId, positions[index], token);
                }
            }

            auditLog.Record(ContentAudit.Anchor(ContentAuditEvents.ItemsReordered, located.Kind, anchorId, located.ClassId, access.Role,
                new Dictionary<string, object?> { ["from"] = before, ["to"] = request.ItemIds.ToArray() }));
            return TransactionOutcome<Result<bool>>.Commit(true);
        }, cancellationToken);
        return changed.IsFailure ? changed.Error! : await ReadAsync(located.Kind, anchorId, cancellationToken);
    }

    /// <summary>
    /// The positions the reordered lessons take: the ones they hold now, ascending, made strictly increasing (positions
    /// are unique per anchor; should two ever tie, the later one moves up by one).
    /// </summary>
    internal static int[] Slots(IEnumerable<int> held)
    {
        var slots = held.Order().ToArray();
        for (var index = 1; index < slots.Length; index++)
        {
            slots[index] = Math.Max(slots[index], slots[index - 1] + 1);
        }

        return slots;
    }

    private async Task<Result<ContentLessonOrderResponse>> ReadAsync(ContentAnchorKind anchorKind, Guid anchorId, CancellationToken cancellationToken)
    {
        var rows = await queries.ListLessonsAsync(anchorKind, anchorId, access.Viewer, cancellationToken);
        var summaries = await reads.SummariesAsync(rows, cancellationToken);
        return new ContentLessonOrderResponse(
            anchorKind.ToString(),
            anchorId,
            summaries,
            ContentOrderToken.Compute(rows.Select(row => (row.Item.Id, row.Item.SortOrder))));
    }

    /// <summary>The anchor (an exact kind name and an existing L1 node or class) in the caller's class scope, or <c>null</c>.</summary>
    private async Task<(ContentAnchorKind Kind, Guid ClassId)?> LocateAsync(string anchorKind, Guid anchorId, CancellationToken cancellationToken)
    {
        if (!ContentWorkflowPolicy.TryParseAnchorKind(anchorKind, out var kind) || anchorId == Guid.Empty)
        {
            return null;
        }

        var location = await anchors.LocateAsync(ContentWorkflowPolicy.NodeKindOf(kind), anchorId, cancellationToken);
        return location is null || !await access.CanAccessClassAsync(location.ClassId, cancellationToken) ? null : (kind, location.ClassId);
    }
}

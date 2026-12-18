using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Content;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Content;

/// <summary>
/// Who the caller is for content governance: the session's user (never an id from the client), their resolved
/// permissions (read on every request) and their class scope (S4).
/// </summary>
public sealed class ContentAccess(ICurrentUser currentUser, ICurrentUserProfile profile, IClassAccessService classAccess)
{
    public Guid UserId => currentUser.UserId ?? Guid.Empty;

    public string? Role => currentUser.Role;

    public bool IsSuperAdmin => string.Equals(currentUser.Role, SystemRoles.SuperAdmin, StringComparison.Ordinal);

    public bool Has(string permission) => profile.Profile?.Permissions.Contains(permission, StringComparer.Ordinal) == true;

    /// <summary>Any of the three content permissions (C0 §6: they open the admin content views).</summary>
    public bool HasAnyContentPermission => ContentWorkflowPolicy.HasAnyContentPermission(profile.Profile?.Permissions);

    public ContentViewer Viewer => new(UserId, IsSuperAdmin, Has(Permissions.ContentReview));

    public Task<bool> CanAccessClassAsync(Guid classId, CancellationToken cancellationToken) =>
        classAccess.CanAccessClassAsync(classId, cancellationToken);
}

/// <summary>A locked item inside the write transaction, with the time of the change.</summary>
public sealed record ContentWriteContext(LockedContentItem Locked, DateTimeOffset Now)
{
    public ContentItemRow Item => Locked.Item;

    public ContentVersionRow? Version(Guid versionId) => Locked.Versions.FirstOrDefault(version => version.Id == versionId);
}

/// <summary>
/// The write path of every change to an existing item (C0; the same shape as the academic commands):
/// <list type="number">
/// <item>Locate the item without a lock; outside the caller's class scope it is answered as not found (404).</item>
/// <item>One transaction: the academic class lock first, then the item lock (G8: the same order for every content
/// write, and L1 writes take the same class lock), then the item is reloaded and the change decided on committed
/// state.</item>
/// <item>A failure rolls back everything (statements already run included); a change commits with its audit event,
/// and the deferred database checks run at that commit.</item>
/// </list>
/// </summary>
public sealed class ContentCommands(
    ITransactionRunner transactions,
    IContentItemRepository items,
    IAcademicAnchors anchors,
    ContentAccess access)
{
    public async Task<Result<T>> RunAsync<T>(
        Guid itemId,
        Func<ContentWriteContext, CancellationToken, Task<Result<T>>> change,
        TimeProvider timeProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(timeProvider);
        var classId = await items.LocateItemAsync(itemId, cancellationToken);
        if (classId is null || !await access.CanAccessClassAsync(classId.Value, cancellationToken))
        {
            return ContentErrors.ItemNotFound;
        }

        return await transactions.ExecuteWithOutcomeAsync<Result<T>>(async token =>
        {
            if (!await anchors.LockClassAsync(classId.Value, token) || await items.LockItemAsync(itemId, token) is not { } locked)
            {
                return TransactionOutcome<Result<T>>.Rollback(ContentErrors.ItemNotFound);
            }

            var result = await change(new ContentWriteContext(locked, timeProvider.GetUtcNow()), token);
            return result.IsFailure ? TransactionOutcome<Result<T>>.Rollback(result) : TransactionOutcome<Result<T>>.Commit(result);
        }, cancellationToken);
    }
}

/// <summary>The audit events of the content module (C0 §7): one per action, same transaction.</summary>
public static class ContentAudit
{
    public static AuditEvent Version(string action, ContentItemRow item, Guid versionId, int number, string? actorRole, IReadOnlyDictionary<string, object?>? changes = null) =>
        new(action, AuditOutcome.Success)
        {
            ActorRole = actorRole,
            EntityType = ContentAuditEvents.EntityVersion,
            EntityId = versionId.ToString(),
            Metadata = new Dictionary<string, object?>
            {
                ["itemId"] = item.Id,
                ["classId"] = item.ClassId,
                ["anchorKind"] = item.AnchorKind.ToString(),
                ["anchorId"] = item.AnchorId,
                ["contentType"] = item.ContentType.ToString(),
                ["versionNumber"] = number,
            },
            Changes = changes,
        };

    public static AuditEvent Item(string action, ContentItemRow item, string? actorRole, IReadOnlyDictionary<string, object?>? changes = null) =>
        new(action, AuditOutcome.Success)
        {
            ActorRole = actorRole,
            EntityType = ContentAuditEvents.EntityItem,
            EntityId = item.Id.ToString(),
            Metadata = new Dictionary<string, object?>
            {
                ["classId"] = item.ClassId,
                ["anchorKind"] = item.AnchorKind.ToString(),
                ["anchorId"] = item.AnchorId,
                ["contentType"] = item.ContentType.ToString(),
            },
            Changes = changes,
        };

    /// <summary>L2.1: an event about the lessons of one anchor (the entity id is the anchor's id).</summary>
    public static AuditEvent Anchor(
        string action, ContentAnchorKind anchorKind, Guid anchorId, Guid classId, string? actorRole, IReadOnlyDictionary<string, object?>? changes = null) =>
        new(action, AuditOutcome.Success)
        {
            ActorRole = actorRole,
            EntityType = ContentAuditEvents.EntityAnchor,
            EntityId = anchorId.ToString(),
            Metadata = new Dictionary<string, object?>
            {
                ["classId"] = classId,
                ["anchorKind"] = anchorKind.ToString(),
                ["anchorId"] = anchorId,
            },
            Changes = changes,
        };

    public static string[] Languages(IEnumerable<TextNoteContent> translations) =>
        translations.Select(translation => translation.LanguageCode).Order(StringComparer.Ordinal).ToArray();

    public static ContentItemRow AsRow(this NewContentItem item) =>
        new(item.Id, item.ClassId, item.AnchorKind, item.AnchorId, item.ContentType, ContentItemStatus.Active, null, 0, false);
}

using LearningPlatform.Application.Academic.Common;
using LearningPlatform.Application.Academic.Subjects;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Platform.CacheGenerations;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Audit;

namespace LearningPlatform.Application.Academic.Hierarchy;

// ---- Reads -----------------------------------------------------------------------------------------------------

/// <summary>
/// A parent's children in display order: a subject's chapters, a chapter's topics or a topic's subtopics. Unknown,
/// deleted or out-of-scope parent: the parent level's <c>404</c>.
/// </summary>
public sealed class ListNodesHandler(HierarchyCommands commands, IAcademicReadQueries reads, AcademicLanguageContextProvider languageContext)
{
    public async Task<Result<PagedResponse<AcademicNodeSummaryResponse>>> HandleAsync(
        AcademicNodeKind childKind, Guid parentId, AcademicNodeListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var parentKind = AcademicHierarchy.ParentOf(childKind)!.Value;
        var chain = await commands.LocateInScopeAsync(parentKind, parentId, cancellationToken) is null
            ? null
            : await reads.GetChainAsync(parentKind, parentId, cancellationToken);
        if (chain is null)
        {
            return AcademicErrors.NotFound(parentKind);
        }

        var languages = await languageContext.GetAsync(cancellationToken);
        var (items, total) = await reads.ListChildrenAsync(
            new NodeListCriteria(
                childKind,
                parentId,
                request.Status is null ? null : Enum.Parse<NodeStatus>(request.Status),
                request.MissingLanguage,
                request.Page,
                request.PageSize),
            cancellationToken);
        return new PagedResponse<AcademicNodeSummaryResponse>(
            items.Select(row => NodeResponses.ToSummary(row, chain, languages)).ToArray(), request.Page, request.PageSize, total);
    }
}

/// <summary>One chapter, topic or subtopic with its translations and ancestors.</summary>
public sealed class GetNodeHandler(HierarchyCommands commands)
{
    public Task<Result<AcademicNodeDetailResponse>> HandleAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default) =>
        commands.DetailAsync(kind, id, cancellationToken);
}

// ---- Create -----------------------------------------------------------------------------------------------------

/// <summary>
/// A new Draft chapter, topic or subtopic at the end of its parent's list, under the class lock: the parent must exist,
/// be in scope and not be Archived (<c>422 academic.node.parent_archived</c>), the edition must be active, at most 100
/// children. Audited as <c>academic.node_created</c>.
/// </summary>
public sealed class CreateNodeHandler(
    ITransactionRunner transactions,
    IAcademicNodeRepository nodes,
    HierarchyCommands commands,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    ICacheGenerationStore cacheGenerations)
{
    public async Task<Result<AcademicNodeDetailResponse>> HandleAsync(
        AcademicNodeKind childKind, Guid parentId, CreateAcademicNodeRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var parentKind = AcademicHierarchy.ParentOf(childKind)!.Value;
        var location = await commands.LocateInScopeAsync(parentKind, parentId, cancellationToken);
        if (location is null)
        {
            return AcademicErrors.NotFound(parentKind);
        }

        var created = await transactions.ExecuteWithOutcomeAsync<Result<Guid>>(async token =>
        {
            if (!await nodes.LockClassAsync(location.ClassId, token))
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AcademicErrors.NotFound(parentKind));
            }

            // Read again under the lock: the parent may have been archived or deleted meanwhile.
            var parent = await nodes.GetNodeAsync(parentKind, parentId, token);
            var edition = await nodes.GetEditionAsync(location.EditionId, token);
            if (parent is null || edition is null)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AcademicErrors.NotFound(parentKind));
            }

            if (!edition.IsActive)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AcademicErrors.EditionNotActive);
            }

            // Rule A (L1.2b.1): no new item below an Archived parent or any Archived ancestor.
            if (await nodes.IsSelfOrAncestorArchivedAsync(parentKind, parentId, token))
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AcademicErrors.ParentArchived);
            }

            if (await nodes.CountChildrenAsync(childKind, parentId, token) >= AcademicNode.MaxChildren)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AcademicErrors.ChildLimitReached);
            }

            var node = AcademicHierarchy.NewChild(childKind, parentId, await nodes.NextChildDisplayOrderAsync(childKind, parentId, token));
            foreach (var translation in request.Translations)
            {
                node.SetContentTranslation(translation.LanguageCode, translation.Name, translation.Description);
            }

            nodes.AddNode(node);
            auditLog.Record(NodeAudit.Event(AcademicAuditEvents.NodeCreated, node, location.ClassId, edition.Id, parentId, currentUser.Role) with
            {
                Changes = new Dictionary<string, object?>
                {
                    ["languages"] = node.GetTranslations().Select(translation => translation.LanguageCode).Order(StringComparer.Ordinal).ToArray(),
                    ["displayOrder"] = node.DisplayOrder,
                },
            });
            // C.1b: the Student browsing cache generation changes in this transaction, together with the data.
            await cacheGenerations.RotateAsync(CacheGeneration.StudentAcademic, token);
            return TransactionOutcome<Result<Guid>>.Commit(node.Id);
        }, cancellationToken);

        return created.IsFailure ? created.Error! : await commands.DetailAsync(childKind, created.Value, cancellationToken);
    }
}

// ---- Translations -----------------------------------------------------------------------------------------------

/// <summary>
/// Adds (no <c>version</c>) or replaces (its <c>version</c>) a translation of a chapter, topic or subtopic, with the
/// subject rules: a missing or stale version is <c>409</c>; Archived is read-only; no change, no write.
/// </summary>
public sealed class SaveNodeTranslationHandler(HierarchyCommands commands, IAuditLog auditLog, ICurrentUser currentUser, AcademicLanguageContextProvider languageContext)
{
    public async Task<Result<AcademicNodeDetailResponse>> HandleAsync(
        AcademicNodeKind kind, Guid id, string languageCode, SaveAcademicTranslationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!(await languageContext.GetAsync(cancellationToken)).IsEnabled(languageCode))
        {
            return AcademicErrors.LanguageNotEnabled;
        }

        return await commands.RunAndDescribeAsync(kind, id, (context, _) =>
        {
            var node = context.Node;
            var existing = node.GetTranslations().SingleOrDefault(translation => translation.LanguageCode == languageCode);
            if (existing is null ? request.Version is not null : !AcademicVersion.Matches(request.Version, existing.Version))
            {
                return Task.FromResult<Result<bool>>(AcademicErrors.VersionConflict);
            }

            if (!node.IsEditable)
            {
                return Task.FromResult<Result<bool>>(AcademicErrors.ArchivedReadOnly);
            }

            var nameBefore = existing?.Name;
            var descriptionBefore = existing?.Description;
            var saved = node.SetContentTranslation(languageCode, request.Name, request.Description);
            if (existing is not null && saved.Name == nameBefore && saved.Description == descriptionBefore)
            {
                return Task.FromResult<Result<bool>>(false);
            }

            auditLog.Record(NodeAudit.Event(AcademicAuditEvents.TranslationSaved, context, currentUser.Role) with
            {
                Changes = new Dictionary<string, object?>
                {
                    ["language"] = languageCode,
                    ["name"] = SubjectAudit.FromTo(nameBefore, saved.Name),
                    ["descriptionChanged"] = saved.Description != descriptionBefore,
                },
            });
            return Task.FromResult<Result<bool>>(true);
        }, cancellationToken);
    }
}

/// <summary>
/// Removes a translation of a chapter, topic or subtopic (version checked) and deletes its row explicitly. A required
/// translation (edition primary language, platform default) of a Published item cannot be removed.
/// </summary>
public sealed class RemoveNodeTranslationHandler(
    HierarchyCommands commands, IAcademicNodeRepository nodes, IAuditLog auditLog, ICurrentUser currentUser, AcademicLanguageContextProvider languageContext)
{
    public async Task<Result<AcademicNodeDetailResponse>> HandleAsync(
        AcademicNodeKind kind, Guid id, string languageCode, AcademicVersionQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!(await languageContext.GetAsync(cancellationToken)).IsEnabled(languageCode))
        {
            return AcademicErrors.LanguageNotEnabled;
        }

        return await commands.RunAndDescribeAsync(kind, id, (context, _) =>
        {
            var node = context.Node;
            var existing = node.GetTranslations().SingleOrDefault(translation => translation.LanguageCode == languageCode);
            if (existing is null)
            {
                return Task.FromResult<Result<bool>>(AcademicErrors.TranslationNotFound);
            }

            if (!AcademicVersion.Matches(query.Version, existing.Version))
            {
                return Task.FromResult<Result<bool>>(AcademicErrors.VersionConflict);
            }

            if (!node.IsEditable)
            {
                return Task.FromResult<Result<bool>>(AcademicErrors.ArchivedReadOnly);
            }

            var required = AcademicLanguages.Required(context.Edition.PrimaryLanguageCode, context.Languages.PlatformDefault);
            if (node.Status == NodeStatus.Published && required.Contains(languageCode, StringComparer.Ordinal))
            {
                return Task.FromResult<Result<bool>>(AcademicErrors.TranslationRequiredLanguage);
            }

            nodes.DeleteTranslation(node.RemoveContentTranslation(languageCode)!);
            auditLog.Record(NodeAudit.Event(AcademicAuditEvents.TranslationRemoved, context, currentUser.Role) with
            {
                Changes = new Dictionary<string, object?> { ["language"] = languageCode },
            });
            return Task.FromResult<Result<bool>>(true);
        }, cancellationToken);
    }
}

// ---- Lifecycle --------------------------------------------------------------------------------------------------

/// <summary>
/// Publish, unpublish, archive, restore and delete of a chapter, topic or subtopic (L1-B §6, §7), each checking the
/// version first. As for subjects, plus the parent rules: an item cannot be published or restored while its parent is
/// Archived (<c>422 academic.node.parent_archived</c>); a Published item under a non-Published ancestor stays hidden
/// (<c>HiddenByAncestor</c>). Children keep their own status (no cascading writes). Delete is a soft delete of a
/// never-published Draft without non-deleted children and not referenced by learning content.
/// </summary>
public sealed class NodeLifecycleHandler(
    HierarchyCommands commands,
    IAcademicNodeRepository nodes,
    IEnumerable<IAcademicReferenceCheck> referenceChecks,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    ICurrentUserProfile profile,
    TimeProvider timeProvider)
{
    public Task<Result<AcademicNodeDetailResponse>> PublishAsync(AcademicNodeKind kind, Guid id, AcademicVersionRequest request, CancellationToken cancellationToken = default) =>
        commands.RunAndDescribeAsync(kind, id, async (context, token) =>
        {
            // Rule A (L1.2b.1): not below an Archived parent or any Archived ancestor (read under the class lock).
            var ancestorArchived = await nodes.IsSelfOrAncestorArchivedAsync(context.Parent.Kind, context.Parent.Id, token);
            return Transition(context, request.Version, AcademicAuditEvents.NodePublished, () => Publish(context, ancestorArchived));
        }, cancellationToken);

    private Result Publish(NodeWriteContext context, bool ancestorArchived)
    {
        var node = context.Node;
        if (!node.CanPublish)
        {
            return AcademicErrors.InvalidTransition;
        }

        if (ancestorArchived)
        {
            return AcademicErrors.ParentArchived;
        }

        var present = node.GetTranslations().Select(translation => translation.LanguageCode).ToHashSet(StringComparer.Ordinal);
        if (AcademicLanguages.Required(context.Edition.PrimaryLanguageCode, context.Languages.PlatformDefault).Any(language => !present.Contains(language)))
        {
            return AcademicErrors.TranslationRequired;
        }

        node.Publish(timeProvider.GetUtcNow());
        return Result.Success();
    }

    public Task<Result<AcademicNodeDetailResponse>> UnpublishAsync(AcademicNodeKind kind, Guid id, AcademicVersionRequest request, CancellationToken cancellationToken = default) =>
        commands.RunAndDescribeAsync(kind, id, (context, _) => Task.FromResult(Transition(context, request.Version, AcademicAuditEvents.NodeUnpublished, () =>
        {
            if (!context.Node.CanUnpublish)
            {
                return AcademicErrors.InvalidTransition;
            }

            context.Node.Unpublish();
            return Result.Success();
        })), cancellationToken);

    public Task<Result<AcademicNodeDetailResponse>> ArchiveAsync(AcademicNodeKind kind, Guid id, AcademicVersionRequest request, CancellationToken cancellationToken = default) =>
        commands.RunAndDescribeAsync(kind, id, (context, _) => Task.FromResult(Transition(context, request.Version, AcademicAuditEvents.NodeArchived, () =>
        {
            var node = context.Node;
            if (!node.CanArchive)
            {
                return AcademicErrors.InvalidTransition;
            }

            if (node.Status == NodeStatus.Published && profile.Profile?.Permissions.Contains(Permissions.AcademicPublish, StringComparer.Ordinal) != true)
            {
                return AcademicErrors.PublishPermissionRequired;
            }

            node.Archive();
            return Result.Success();
        })), cancellationToken);

    public Task<Result<AcademicNodeDetailResponse>> RestoreAsync(AcademicNodeKind kind, Guid id, AcademicVersionRequest request, CancellationToken cancellationToken = default) =>
        commands.RunAndDescribeAsync(kind, id, async (context, token) =>
        {
            // Rule A (L1.2b.1): not below an Archived parent or any Archived ancestor (read under the class lock).
            var ancestorArchived = await nodes.IsSelfOrAncestorArchivedAsync(context.Parent.Kind, context.Parent.Id, token);
            return Transition(context, request.Version, AcademicAuditEvents.NodeRestored, () =>
            {
                if (!context.Node.CanRestore)
                {
                    return AcademicErrors.InvalidTransition;
                }

                if (ancestorArchived)
                {
                    return AcademicErrors.ParentArchived;
                }

                context.Node.Restore();
                return Result.Success();
            });
        }, cancellationToken);

    public Task<Result> DeleteAsync(AcademicNodeKind kind, Guid id, AcademicVersionQuery query, CancellationToken cancellationToken = default) =>
        commands.RunAsync(kind, id, async (context, token) =>
        {
            var node = context.Node;
            if (!AcademicVersion.Matches(query.Version, node.Version))
            {
                return AcademicErrors.VersionConflict;
            }

            if (node.WasEverPublished)
            {
                return AcademicErrors.PreviouslyPublished;
            }

            if (!node.CanDelete)
            {
                return AcademicErrors.InvalidTransition;
            }

            if (await nodes.HasChildrenAsync(kind, node.Id, token))
            {
                return AcademicErrors.HasChildren;
            }

            foreach (var check in referenceChecks)
            {
                if (await check.IsReferencedAsync(kind, node.Id, token))
                {
                    return AcademicErrors.Referenced;
                }
            }

            node.MarkDeleted(timeProvider.GetUtcNow(), currentUser.UserId);
            auditLog.Record(NodeAudit.Event(AcademicAuditEvents.NodeDeleted, context, currentUser.Role));
            return true;
        }, cancellationToken);

    private Result<bool> Transition(NodeWriteContext context, string version, string action, Func<Result> apply)
    {
        var node = context.Node;
        if (!AcademicVersion.Matches(version, node.Version))
        {
            return AcademicErrors.VersionConflict;
        }

        var before = node.Status;
        var applied = apply();
        if (applied.IsFailure)
        {
            return applied.Error!;
        }

        auditLog.Record(NodeAudit.Event(action, context, currentUser.Role) with
        {
            Changes = new Dictionary<string, object?> { ["status"] = SubjectAudit.FromTo(before.ToString(), node.Status.ToString()) },
        });
        return true;
    }
}

// ---- Reorder ----------------------------------------------------------------------------------------------------

/// <summary>
/// Rewrites the order of a parent's children (chapters, topics or subtopics) under the class lock, with the subject
/// rules: exactly the parent's non-deleted children (Archived included), each with its current version; positions
/// 1..n; only moved items are written; the same order is no write and no audit. Audited as
/// <c>academic.children_reordered</c> on the parent. The answer is the new list (one page of up to 100).
/// </summary>
public sealed class ReorderNodesHandler(
    ITransactionRunner transactions,
    IAcademicNodeRepository nodes,
    IAcademicReadQueries reads,
    HierarchyCommands commands,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    AcademicLanguageContextProvider languageContext,
    ICacheGenerationStore cacheGenerations)
{
    public async Task<Result<PagedResponse<AcademicNodeSummaryResponse>>> HandleAsync(
        AcademicNodeKind childKind, Guid parentId, ReorderAcademicNodesRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var parentKind = AcademicHierarchy.ParentOf(childKind)!.Value;
        var location = await commands.LocateInScopeAsync(parentKind, parentId, cancellationToken);
        if (location is null)
        {
            return AcademicErrors.NotFound(parentKind);
        }

        var outcome = await transactions.ExecuteWithOutcomeAsync<Result>(async token =>
        {
            if (!await nodes.LockClassAsync(location.ClassId, token)
                || await nodes.GetNodeAsync(parentKind, parentId, token) is not { } parent
                || await nodes.GetEditionAsync(location.EditionId, token) is not { } edition)
            {
                return TransactionOutcome<Result>.Rollback(AcademicErrors.NotFound(parentKind));
            }

            if (!edition.IsActive)
            {
                return TransactionOutcome<Result>.Rollback(AcademicErrors.EditionNotActive);
            }

            // Rule B (L1.2b.1): the children of an Archived parent keep their order. Only the DIRECT parent counts:
            // a Draft, unpublished or archived higher ancestor does not prevent reordering.
            if (parent.Status == NodeStatus.Archived)
            {
                return TransactionOutcome<Result>.Rollback(AcademicErrors.ParentArchived);
            }

            var siblings = await nodes.GetChildrenForReorderAsync(childKind, parentId, token);
            var byId = siblings.ToDictionary(node => node.Id);
            if (request.Items.Count != siblings.Count || request.Items.Any(item => !byId.ContainsKey(item.Id)))
            {
                return TransactionOutcome<Result>.Rollback(AcademicErrors.SiblingsMismatch);
            }

            if (request.Items.Any(item => !AcademicVersion.Matches(item.Version, byId[item.Id].Version)))
            {
                return TransactionOutcome<Result>.Rollback(AcademicErrors.VersionConflict);
            }

            var moved = 0;
            for (var position = 1; position <= request.Items.Count; position++)
            {
                var node = byId[request.Items[position - 1].Id];
                if (node.DisplayOrder != position)
                {
                    node.MoveTo(position);
                    moved++;
                }
            }

            if (moved == 0)
            {
                return TransactionOutcome<Result>.Rollback(Result.Success());
            }

            auditLog.Record(new AuditEvent(AcademicAuditEvents.ChildrenReordered, AuditOutcome.Success)
            {
                ActorRole = currentUser.Role,
                EntityType = NodeAudit.EntityType(parentKind),
                EntityId = parentId.ToString(),
                Metadata = new Dictionary<string, object?>
                {
                    ["childKind"] = childKind.ToString(),
                    ["classId"] = location.ClassId,
                    ["editionId"] = edition.Id,
                    ["count"] = request.Items.Count,
                },
                Changes = new Dictionary<string, object?> { ["ids"] = request.Items.Select(item => item.Id).ToArray() },
            });

            // C.1b: the Student browsing cache generation changes in this transaction, together with the data.
            await cacheGenerations.RotateAsync(CacheGeneration.StudentAcademic, token);
            return TransactionOutcome<Result>.Commit(Result.Success());
        }, cancellationToken);

        if (outcome.IsFailure)
        {
            return outcome.Error!;
        }

        var chain = await reads.GetChainAsync(parentKind, parentId, cancellationToken);
        if (chain is null)
        {
            return AcademicErrors.NotFound(parentKind);
        }

        var languages = await languageContext.GetAsync(cancellationToken);
        var (items, total) = await reads.ListChildrenAsync(
            new NodeListCriteria(childKind, parentId, null, null, 1, AcademicNode.MaxChildren), cancellationToken);
        return new PagedResponse<AcademicNodeSummaryResponse>(
            items.Select(row => NodeResponses.ToSummary(row, chain, languages)).ToArray(), 1, AcademicNode.MaxChildren, total);
    }
}

using LearningPlatform.Application.Academic.Common;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Platform.CacheGenerations;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Audit;

namespace LearningPlatform.Application.Academic.Hierarchy;

/// <summary>A loaded, locked chapter, topic or subtopic with its parent and edition, inside the write transaction.</summary>
public sealed record NodeWriteContext(
    AcademicNode Node, AcademicNode Parent, CurriculumEdition Edition, Guid ClassId, AcademicLanguageContext Languages);

/// <summary>Where a parent item sits (its class and edition, through its subject).</summary>
public sealed record ParentLocation(Guid ClassId, Guid EditionId);

/// <summary>
/// The shared write and read path of chapters, topics and subtopics (L1.2b), the same discipline as
/// <see cref="Subjects.SubjectCommands"/>:
/// <list type="number">
/// <item>The item's class (through its subject) is read and checked against <see cref="IClassAccessService"/>; unknown,
/// deleted or out of scope: the level's <c>404</c>. Ids come from the database, never from the client.</item>
/// <item>One transaction: the class lock (<see cref="IAcademicNodeRepository.LockClassAsync"/>, the same single lock as
/// every subject write of the class, so there is no lock ordering to get wrong), then the item WITH its translations,
/// its parent and its edition (a retired edition refuses writes). Every check that depends on committed state runs
/// after the lock.</item>
/// <item>A failure or "no change" rolls back: nothing written, nothing audited. A change commits with its audit event.</item>
/// </list>
/// </summary>
public sealed class HierarchyCommands(
    ITransactionRunner transactions,
    IAcademicNodeRepository nodes,
    IAcademicReadQueries reads,
    IClassAccessService classAccess,
    AcademicLanguageContextProvider languageContext,
    ICacheGenerationStore cacheGenerations)
{
    /// <summary>The class and edition of an existing parent of any level, without a lock; <c>null</c> when it does not exist.</summary>
    public async Task<ParentLocation?> LocateAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default)
    {
        if (kind == AcademicNodeKind.Subject)
        {
            return await nodes.GetNodeAsync(AcademicNodeKind.Subject, id, cancellationToken) is Subject subject
                ? new ParentLocation(subject.ClassId, subject.EditionId)
                : null;
        }

        var location = await nodes.GetNodeLocationAsync(kind, id, cancellationToken);
        return location is null ? null : new ParentLocation(location.ClassId, location.EditionId);
    }

    /// <summary>Whether the item exists and its class is in the caller's scope (both otherwise answered the same: 404).</summary>
    public async Task<ParentLocation?> LocateInScopeAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default)
    {
        var location = await LocateAsync(kind, id, cancellationToken);
        return location is not null && await classAccess.CanAccessClassAsync(location.ClassId, cancellationToken) ? location : null;
    }

    /// <summary>Runs <paramref name="change"/> on a chapter, topic or subtopic; its value says whether anything changed.</summary>
    public async Task<Result> RunAsync(
        AcademicNodeKind kind,
        Guid id,
        Func<NodeWriteContext, CancellationToken, Task<Result<bool>>> change,
        CancellationToken cancellationToken = default)
    {
        var languages = await languageContext.GetAsync(cancellationToken);
        var location = await nodes.GetNodeLocationAsync(kind, id, cancellationToken);
        if (location is null || !await classAccess.CanAccessClassAsync(location.ClassId, cancellationToken))
        {
            return AcademicErrors.NotFound(kind);
        }

        return await transactions.ExecuteWithOutcomeAsync<Result>(async token =>
        {
            if (!await nodes.LockClassAsync(location.ClassId, token))
            {
                return TransactionOutcome<Result>.Rollback(AcademicErrors.NotFound(kind));
            }

            var node = await nodes.GetNodeForUpdateAsync(kind, id, token);
            var parent = await nodes.GetNodeAsync(location.ParentKind, location.ParentId, token);
            var edition = await nodes.GetEditionAsync(location.EditionId, token);
            if (node is null || parent is null || edition is null)
            {
                return TransactionOutcome<Result>.Rollback(AcademicErrors.NotFound(kind));
            }

            if (!edition.IsActive)
            {
                return TransactionOutcome<Result>.Rollback(AcademicErrors.EditionNotActive);
            }

            var outcome = await change(new NodeWriteContext(node, parent, edition, location.ClassId, languages), token);
            if (outcome.IsFailure)
            {
                return TransactionOutcome<Result>.Rollback(outcome.Error!);
            }

            if (!outcome.Value)
            {
                return TransactionOutcome<Result>.Rollback(Result.Success());
            }

            // C.1b: the Student browsing cache generation changes in this transaction, together with the data.
            await cacheGenerations.RotateAsync(CacheGeneration.StudentAcademic, token);
            return TransactionOutcome<Result>.Commit(Result.Success());
        }, cancellationToken);
    }

    /// <summary>The item's committed state, with its ancestors, for the response.</summary>
    public async Task<Result<AcademicNodeDetailResponse>> DetailAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default)
    {
        var row = await reads.GetNodeRowAsync(kind, id, cancellationToken);
        var chain = row is null ? null : await reads.GetChainAsync(AcademicHierarchy.ParentOf(kind)!.Value, row.ParentId, cancellationToken);
        if (row is null || chain is null || !await classAccess.CanAccessClassAsync(chain[0].ClassId, cancellationToken))
        {
            return AcademicErrors.NotFound(kind);
        }

        return NodeResponses.ToDetail(row, chain, await languageContext.GetAsync(cancellationToken));
    }

    public async Task<Result<AcademicNodeDetailResponse>> RunAndDescribeAsync(
        AcademicNodeKind kind,
        Guid id,
        Func<NodeWriteContext, CancellationToken, Task<Result<bool>>> change,
        CancellationToken cancellationToken = default)
    {
        var outcome = await RunAsync(kind, id, change, cancellationToken);
        return outcome.IsFailure ? outcome.Error! : await DetailAsync(kind, id, cancellationToken);
    }
}

/// <summary>Audit events of chapter, topic and subtopic writes (<see cref="AcademicAuditEvents"/>).</summary>
public static class NodeAudit
{
    public static string EntityType(AcademicNodeKind kind) => kind switch
    {
        AcademicNodeKind.Subject => AcademicAuditEvents.EntitySubject,
        AcademicNodeKind.Chapter => AcademicAuditEvents.EntityChapter,
        AcademicNodeKind.Topic => AcademicAuditEvents.EntityTopic,
        _ => AcademicAuditEvents.EntitySubtopic,
    };

    public static AuditEvent Event(string action, AcademicNode node, Guid classId, Guid editionId, Guid parentId, string? actorRole) =>
        new(action, AuditOutcome.Success)
        {
            ActorRole = actorRole,
            EntityType = EntityType(node.Kind),
            EntityId = node.Id.ToString(),
            Metadata = new Dictionary<string, object?>
            {
                ["kind"] = node.Kind.ToString(),
                ["classId"] = classId,
                ["editionId"] = editionId,
                ["parentId"] = parentId,
            },
        };

    public static AuditEvent Event(string action, NodeWriteContext context, string? actorRole) =>
        Event(action, context.Node, context.ClassId, context.Edition.Id, context.Parent.Id, actorRole);
}

/// <summary>Maps chapter, topic and subtopic rows to the admin API responses (the same shape as subjects).</summary>
public static class NodeResponses
{
    /// <param name="parentChain">The path from the subject down to the item's parent.</param>
    public static AcademicNodeSummaryResponse ToSummary(NodeRow row, IReadOnlyList<ChainItem> parentChain, AcademicLanguageContext context)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(parentChain);
        ArgumentNullException.ThrowIfNull(context);
        var subject = parentChain[0];
        var languages = row.Translations.Select(translation => translation.LanguageCode).Order(StringComparer.Ordinal).ToArray();
        var display = AcademicLanguages.DisplayTranslation(row.Translations, context, subject.EditionPrimaryLanguage);
        var required = AcademicLanguages.Required(subject.EditionPrimaryLanguage, context.PlatformDefault);
        var visibility = row.Status != NodeStatus.Published
            ? AcademicVisibility.NotPublished
            : parentChain.All(ancestor => ancestor.Status == NodeStatus.Published) ? AcademicVisibility.Visible : AcademicVisibility.HiddenByAncestor;

        return new AcademicNodeSummaryResponse(
            row.Id,
            row.Kind.ToString(),
            row.ParentId,
            subject.ClassId,
            subject.EditionId,
            Code: null,
            Groups: [],
            row.DisplayOrder,
            row.Status.ToString(),
            visibility,
            display?.Name,
            display?.LanguageCode,
            display is not null && display.LanguageCode != context.InterfaceLanguage,
            languages,
            context.EnabledLanguages.Where(language => !languages.Contains(language, StringComparer.Ordinal)).ToArray(),
            required.Where(language => !languages.Contains(language, StringComparer.Ordinal)).ToArray(),
            row.ChildCount,
            AcademicVersion.Format(row.Version),
            row.CreatedAt,
            row.UpdatedAt);
    }

    public static AcademicNodeDetailResponse ToDetail(NodeRow row, IReadOnlyList<ChainItem> parentChain, AcademicLanguageContext context) =>
        new(
            ToSummary(row, parentChain, context),
            row.Translations
                .OrderBy(translation => translation.LanguageCode, StringComparer.Ordinal)
                .Select(translation => new AcademicTranslationResponse(
                    translation.LanguageCode, translation.Name, translation.Description, AcademicVersion.Format(translation.Version)))
                .ToArray(),
            row.PublishedAt,
            row.FirstPublishedAt,
            parentChain
                .Select(ancestor => new AcademicAncestorResponse(
                    ancestor.Kind.ToString(),
                    ancestor.Id,
                    AcademicLanguages.DisplayTranslation(ancestor.Translations, context, ancestor.EditionPrimaryLanguage)?.Name))
                .ToArray());
}

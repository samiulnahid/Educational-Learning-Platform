using LearningPlatform.Application.Academic.Common;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Platform.CacheGenerations;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Academic;

namespace LearningPlatform.Application.Academic.Subjects;

// ---- Reads -----------------------------------------------------------------------------------------------------

/// <summary><c>GET /academic/editions</c>: the curriculum editions (one provisional edition in L1).</summary>
public sealed class ListEditionsHandler(IAcademicReadQueries reads)
{
    public async Task<PagedResponse<CurriculumEditionResponse>> HandleAsync(AcademicPageRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (items, total) = await reads.ListEditionsAsync(request.Page, request.PageSize, cancellationToken);
        return new PagedResponse<CurriculumEditionResponse>(
            items.Select(edition => new CurriculumEditionResponse(
                edition.Id,
                edition.Code,
                edition.Label,
                edition.Board,
                edition.Stream.ToString(),
                edition.PrimaryLanguageCode,
                edition.Status.ToString(),
                edition.IsProvisional,
                edition.OfficialTitle,
                edition.OfficialYear)).ToArray(),
            request.Page,
            request.PageSize,
            total);
    }
}

/// <summary><c>GET /academic/classes</c>: the classes within the caller's class scope, with subject counts.</summary>
public sealed class ListClassesHandler(IAcademicReadQueries reads, IClassAccessService classAccess)
{
    public async Task<PagedResponse<ClassSummaryResponse>> HandleAsync(ClassListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var scope = await classAccess.GetScopeAsync(cancellationToken);
        var (items, total) = await reads.ListClassesAsync(
            new ClassScopeFilter(scope.AllClasses, scope.ClassIds.ToArray()), request.EditionId, request.Page, request.PageSize, cancellationToken);
        return new PagedResponse<ClassSummaryResponse>(
            items.Select(row => new ClassSummaryResponse(
                row.Id,
                row.Grade,
                row.Grade >= Class.FirstGroupGrade,
                new SubjectCountsResponse(row.Draft, row.Published, row.Archived))).ToArray(),
            request.Page,
            request.PageSize,
            total);
    }
}

/// <summary><c>GET /academic/classes/{classId}/subjects</c>: a class's subjects in display order.</summary>
public sealed class ListSubjectsHandler(
    IAcademicReadQueries reads,
    IAcademicNodeRepository nodes,
    IClassAccessService classAccess,
    AcademicLanguageContextProvider languageContext)
{
    public async Task<Result<PagedResponse<AcademicNodeSummaryResponse>>> HandleAsync(
        Guid classId, SubjectListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await classAccess.CanAccessClassAsync(classId, cancellationToken) || await nodes.GetClassAsync(classId, cancellationToken) is null)
        {
            return AcademicErrors.ClassNotFound;
        }

        var languages = await languageContext.GetAsync(cancellationToken);
        var (items, total) = await reads.ListSubjectsAsync(
            new SubjectListCriteria(
                classId,
                request.EditionId,
                request.Status is null ? null : Enum.Parse<NodeStatus>(request.Status),
                request.Group is null ? null : Enum.Parse<SubjectGroup>(request.Group),
                request.MissingLanguage,
                request.Page,
                request.PageSize),
            cancellationToken);
        return new PagedResponse<AcademicNodeSummaryResponse>(
            items.Select(row => SubjectResponses.ToSummary(row, languages)).ToArray(), request.Page, request.PageSize, total);
    }
}

/// <summary><c>GET /academic/subjects/{id}</c>: one subject with its translations.</summary>
public sealed class GetSubjectHandler(SubjectCommands commands)
{
    public Task<Result<AcademicNodeDetailResponse>> HandleAsync(Guid subjectId, CancellationToken cancellationToken = default) =>
        commands.DetailAsync(subjectId, cancellationToken);
}

// ---- Create, update ---------------------------------------------------------------------------------------------

/// <summary>
/// <c>POST /academic/classes/{classId}/subjects</c>: a new Draft subject at the end of its class and edition, under the
/// class lock: the class must be in scope, the edition must exist and be active, groups only for Classes 9–12, the
/// code unused among the class's non-deleted subjects of the edition, at most 100 subjects. Audited as
/// <c>academic.node_created</c>.
/// </summary>
public sealed class CreateSubjectHandler(
    ITransactionRunner transactions,
    IAcademicNodeRepository nodes,
    IClassAccessService classAccess,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    SubjectCommands commands,
    ICacheGenerationStore cacheGenerations)
{
    public async Task<Result<AcademicNodeDetailResponse>> HandleAsync(Guid classId, CreateSubjectRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await classAccess.CanAccessClassAsync(classId, cancellationToken))
        {
            return AcademicErrors.ClassNotFound;
        }

        var groups = (request.Groups ?? []).Select(Enum.Parse<SubjectGroup>).Distinct().ToArray();
        var created = await transactions.ExecuteWithOutcomeAsync<Result<Guid>>(async token =>
        {
            if (!await nodes.LockClassAsync(classId, token) || await nodes.GetClassAsync(classId, token) is not { } schoolClass)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AcademicErrors.ClassNotFound);
            }

            var edition = await nodes.GetEditionAsync(request.EditionId, token);
            if (edition is null)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AcademicErrors.EditionNotFound);
            }

            if (!edition.IsActive)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AcademicErrors.EditionNotActive);
            }

            if (groups.Length > 0 && !schoolClass.SupportsGroups)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AcademicErrors.SubjectGroupsNotAllowed);
            }

            var code = request.Code.Trim().ToUpperInvariant();
            if (await nodes.SubjectCodeExistsAsync(edition.Id, classId, code, null, token))
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AcademicErrors.SubjectCodeTaken);
            }

            if (await nodes.CountSubjectsAsync(classId, edition.Id, token) >= AcademicNode.MaxChildren)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AcademicErrors.ChildLimitReached);
            }

            var subject = new Subject(edition, schoolClass, code, await nodes.NextSubjectDisplayOrderAsync(classId, edition.Id, token), groups);
            foreach (var translation in request.Translations)
            {
                subject.SetTranslation(translation.LanguageCode, translation.Name, translation.Description);
            }

            nodes.AddSubject(subject);
            auditLog.Record(SubjectAudit.Event(AcademicAuditEvents.NodeCreated, subject, currentUser.Role) with
            {
                Changes = new Dictionary<string, object?>
                {
                    ["subjectCode"] = subject.Code,
                    ["groups"] = SubjectAudit.GroupNames(groups),
                    ["languages"] = subject.Translations.Select(translation => translation.LanguageCode).Order(StringComparer.Ordinal).ToArray(),
                    ["displayOrder"] = subject.DisplayOrder,
                },
            });
            // C.1b: the Student browsing cache generation changes in this transaction, together with the data.
            await cacheGenerations.RotateAsync(CacheGeneration.StudentAcademic, token);
            return TransactionOutcome<Result<Guid>>.Commit(subject.Id);
        }, cancellationToken);

        return created.IsFailure ? created.Error! : await commands.DetailAsync(created.Value, cancellationToken);
    }
}

/// <summary>
/// <c>PUT /academic/subjects/{id}</c>: the code and the groups (the class and the edition never change). Version
/// checked; Archived is read-only; groups only for Classes 9–12; a new code must be unused. No change: no write, no
/// audit. A group-only change still writes the subject's row, so its version changes. Audited as
/// <c>academic.node_updated</c> with the changed values.
/// </summary>
public sealed class UpdateSubjectHandler(SubjectCommands commands, IAcademicNodeRepository nodes, IAuditLog auditLog, ICurrentUser currentUser)
{
    public Task<Result<AcademicNodeDetailResponse>> HandleAsync(Guid subjectId, UpdateSubjectRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var groups = request.Groups.Select(Enum.Parse<SubjectGroup>).Distinct().ToArray();
        var code = request.Code.Trim().ToUpperInvariant();

        return commands.RunAndDescribeAsync(subjectId, async (context, token) =>
        {
            var subject = context.Subject;
            if (!AcademicVersion.Matches(request.Version, subject.Version))
            {
                return AcademicErrors.VersionConflict;
            }

            if (!subject.IsEditable)
            {
                return AcademicErrors.ArchivedReadOnly;
            }

            if (groups.Length > 0 && !context.Class.SupportsGroups)
            {
                return AcademicErrors.SubjectGroupsNotAllowed;
            }

            var groupsBefore = subject.Groups.Select(group => group.GroupCode).ToHashSet();
            var codeChanged = code != subject.Code;
            var groupsChanged = !groupsBefore.SetEquals(groups);
            if (!codeChanged && !groupsChanged)
            {
                return false;
            }

            if (codeChanged && await nodes.SubjectCodeExistsAsync(subject.EditionId, subject.ClassId, code, subject.Id, token))
            {
                return AcademicErrors.SubjectCodeTaken;
            }

            var changes = new Dictionary<string, object?>();
            if (codeChanged)
            {
                changes["subjectCode"] = SubjectAudit.FromTo(subject.Code, code);
                subject.ChangeCode(code);
            }

            if (groupsChanged)
            {
                changes["groups"] = SubjectAudit.FromTo(SubjectAudit.GroupNames(groupsBefore), SubjectAudit.GroupNames(groups));
                nodes.DeleteGroupAssignments(subject.SetGroups(context.Class, groups));
            }

            nodes.MarkChanged(subject);
            auditLog.Record(SubjectAudit.Event(AcademicAuditEvents.NodeUpdated, subject, currentUser.Role) with { Changes = changes });
            return true;
        }, cancellationToken);
    }
}

// ---- Translations -----------------------------------------------------------------------------------------------

/// <summary>
/// <c>PUT /academic/subjects/{id}/translations/{languageCode}</c>: adds a translation (no <c>version</c>) or replaces one
/// (its current <c>version</c>); a missing or stale version is <c>409</c>, so nothing is overwritten blindly and no
/// duplicate is created. Archived is read-only. No change: no write, no audit. Audited as
/// <c>academic.translation_saved</c> (language, the name before and after, whether the description changed).
/// </summary>
public sealed class SaveSubjectTranslationHandler(SubjectCommands commands, IAuditLog auditLog, ICurrentUser currentUser, AcademicLanguageContextProvider languageContext)
{
    public async Task<Result<AcademicNodeDetailResponse>> HandleAsync(
        Guid subjectId, string languageCode, SaveAcademicTranslationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!(await languageContext.GetAsync(cancellationToken)).IsEnabled(languageCode))
        {
            return AcademicErrors.LanguageNotEnabled;
        }

        return await commands.RunAndDescribeAsync(subjectId, (context, _) =>
        {
            var subject = context.Subject;
            var existing = subject.Translations.SingleOrDefault(translation => translation.LanguageCode == languageCode);
            if (existing is null ? request.Version is not null : !AcademicVersion.Matches(request.Version, existing.Version))
            {
                return Task.FromResult<Result<bool>>(AcademicErrors.VersionConflict);
            }

            if (!subject.IsEditable)
            {
                return Task.FromResult<Result<bool>>(AcademicErrors.ArchivedReadOnly);
            }

            var nameBefore = existing?.Name;
            var descriptionBefore = existing?.Description;
            var saved = subject.SetTranslation(languageCode, request.Name, request.Description);
            if (existing is not null && saved.Name == nameBefore && saved.Description == descriptionBefore)
            {
                return Task.FromResult<Result<bool>>(false);
            }

            auditLog.Record(SubjectAudit.Event(AcademicAuditEvents.TranslationSaved, subject, currentUser.Role) with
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
/// <c>DELETE /academic/subjects/{id}/translations/{languageCode}?version=</c>: removes a translation (version checked)
/// and deletes its row explicitly. A required translation (edition primary language, platform default) of a Published
/// subject cannot be removed. Archived is read-only. Audited as <c>academic.translation_removed</c>.
/// </summary>
public sealed class RemoveSubjectTranslationHandler(
    SubjectCommands commands, IAcademicNodeRepository nodes, IAuditLog auditLog, ICurrentUser currentUser, AcademicLanguageContextProvider languageContext)
{
    public async Task<Result<AcademicNodeDetailResponse>> HandleAsync(
        Guid subjectId, string languageCode, AcademicVersionQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!(await languageContext.GetAsync(cancellationToken)).IsEnabled(languageCode))
        {
            return AcademicErrors.LanguageNotEnabled;
        }

        return await commands.RunAndDescribeAsync(subjectId, (context, _) =>
        {
            var subject = context.Subject;
            var existing = subject.Translations.SingleOrDefault(translation => translation.LanguageCode == languageCode);
            if (existing is null)
            {
                return Task.FromResult<Result<bool>>(AcademicErrors.TranslationNotFound);
            }

            if (!AcademicVersion.Matches(query.Version, existing.Version))
            {
                return Task.FromResult<Result<bool>>(AcademicErrors.VersionConflict);
            }

            if (!subject.IsEditable)
            {
                return Task.FromResult<Result<bool>>(AcademicErrors.ArchivedReadOnly);
            }

            var required = AcademicLanguages.Required(context.Edition.PrimaryLanguageCode, context.Languages.PlatformDefault);
            if (subject.Status == NodeStatus.Published && required.Contains(languageCode, StringComparer.Ordinal))
            {
                return Task.FromResult<Result<bool>>(AcademicErrors.TranslationRequiredLanguage);
            }

            nodes.DeleteTranslation(subject.RemoveTranslation(languageCode)!);
            auditLog.Record(SubjectAudit.Event(AcademicAuditEvents.TranslationRemoved, subject, currentUser.Role) with
            {
                Changes = new Dictionary<string, object?> { ["language"] = languageCode },
            });
            return Task.FromResult<Result<bool>>(true);
        }, cancellationToken);
    }
}

// ---- Lifecycle --------------------------------------------------------------------------------------------------

/// <summary>
/// Publish, unpublish, archive, restore and delete of a subject (L1-B §6, §7). Each checks the version first.
/// <list type="bullet">
/// <item>Publish (Draft only): the edition's primary-language and the platform-default translations must exist.</item>
/// <item>Unpublish (Published only), Restore (Archived only), Archive (Draft or Published; a Published subject also
/// needs <c>academic.publish</c>, otherwise <c>403</c>).</item>
/// <item>Delete: soft delete of a Draft that was never published, without non-deleted chapters and not referenced by
/// learning content; never a hard delete.</item>
/// </list>
/// Children keep their own status (no cascading writes).
/// </summary>
public sealed class SubjectLifecycleHandler(
    SubjectCommands commands,
    IAcademicNodeRepository nodes,
    IEnumerable<IAcademicReferenceCheck> referenceChecks,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    ICurrentUserProfile profile,
    TimeProvider timeProvider)
{
    public Task<Result<AcademicNodeDetailResponse>> PublishAsync(Guid subjectId, AcademicVersionRequest request, CancellationToken cancellationToken = default) =>
        commands.RunAndDescribeAsync(subjectId, (context, _) => Task.FromResult(Transition(context, request.Version, AcademicAuditEvents.NodePublished, subject =>
        {
            if (!subject.CanPublish)
            {
                return AcademicErrors.InvalidTransition;
            }

            var present = subject.Translations.Select(translation => translation.LanguageCode).ToHashSet(StringComparer.Ordinal);
            if (AcademicLanguages.Required(context.Edition.PrimaryLanguageCode, context.Languages.PlatformDefault).Any(language => !present.Contains(language)))
            {
                return AcademicErrors.TranslationRequired;
            }

            subject.Publish(timeProvider.GetUtcNow());
            return Result.Success();
        })), cancellationToken);

    public Task<Result<AcademicNodeDetailResponse>> UnpublishAsync(Guid subjectId, AcademicVersionRequest request, CancellationToken cancellationToken = default) =>
        commands.RunAndDescribeAsync(subjectId, (context, _) => Task.FromResult(Transition(context, request.Version, AcademicAuditEvents.NodeUnpublished, subject =>
        {
            if (!subject.CanUnpublish)
            {
                return AcademicErrors.InvalidTransition;
            }

            subject.Unpublish();
            return Result.Success();
        })), cancellationToken);

    public Task<Result<AcademicNodeDetailResponse>> ArchiveAsync(Guid subjectId, AcademicVersionRequest request, CancellationToken cancellationToken = default) =>
        commands.RunAndDescribeAsync(subjectId, (context, _) => Task.FromResult(Transition(context, request.Version, AcademicAuditEvents.NodeArchived, subject =>
        {
            if (!subject.CanArchive)
            {
                return AcademicErrors.InvalidTransition;
            }

            if (subject.Status == NodeStatus.Published && profile.Profile?.Permissions.Contains(Permissions.AcademicPublish, StringComparer.Ordinal) != true)
            {
                return AcademicErrors.PublishPermissionRequired;
            }

            subject.Archive();
            return Result.Success();
        })), cancellationToken);

    public Task<Result<AcademicNodeDetailResponse>> RestoreAsync(Guid subjectId, AcademicVersionRequest request, CancellationToken cancellationToken = default) =>
        commands.RunAndDescribeAsync(subjectId, (context, _) => Task.FromResult(Transition(context, request.Version, AcademicAuditEvents.NodeRestored, subject =>
        {
            if (!subject.CanRestore)
            {
                return AcademicErrors.InvalidTransition;
            }

            subject.Restore();
            return Result.Success();
        })), cancellationToken);

    public Task<Result> DeleteAsync(Guid subjectId, AcademicVersionQuery query, CancellationToken cancellationToken = default) =>
        commands.RunAsync(subjectId, async (context, token) =>
        {
            var subject = context.Subject;
            if (!AcademicVersion.Matches(query.Version, subject.Version))
            {
                return AcademicErrors.VersionConflict;
            }

            if (subject.WasEverPublished)
            {
                return AcademicErrors.PreviouslyPublished;
            }

            if (!subject.CanDelete)
            {
                return AcademicErrors.InvalidTransition;
            }

            if (await nodes.SubjectHasChildrenAsync(subject.Id, token))
            {
                return AcademicErrors.HasChildren;
            }

            foreach (var check in referenceChecks)
            {
                if (await check.IsReferencedAsync(AcademicNodeKind.Subject, subject.Id, token))
                {
                    return AcademicErrors.Referenced;
                }
            }

            subject.MarkDeleted(timeProvider.GetUtcNow(), currentUser.UserId);
            auditLog.Record(SubjectAudit.Event(AcademicAuditEvents.NodeDeleted, subject, currentUser.Role) with
            {
                Changes = new Dictionary<string, object?> { ["subjectCode"] = subject.Code },
            });
            return true;
        }, cancellationToken);

    private Result<bool> Transition(SubjectWriteContext context, string version, string action, Func<Subject, Result> apply)
    {
        var subject = context.Subject;
        if (!AcademicVersion.Matches(version, subject.Version))
        {
            return AcademicErrors.VersionConflict;
        }

        var before = subject.Status;
        var applied = apply(subject);
        if (applied.IsFailure)
        {
            return applied.Error!;
        }

        auditLog.Record(SubjectAudit.StatusChange(action, subject, before, currentUser.Role));
        return true;
    }
}

// ---- Reorder ----------------------------------------------------------------------------------------------------

/// <summary>
/// <c>PUT /academic/classes/{classId}/subjects/order</c>: under the class lock, the request must list exactly the
/// class's non-deleted subjects of the edition (Archived included; otherwise <c>409 academic.reorder.siblings_mismatch</c>),
/// each with its current version (otherwise <c>409 academic.node.version_conflict</c>). Positions are rewritten as
/// 1..n; only moved subjects are written. The same order: no write, no audit. Audited as
/// <c>academic.children_reordered</c> on the class. The answer is the new list (one page of up to 100).
/// </summary>
public sealed class ReorderSubjectsHandler(
    ITransactionRunner transactions,
    IAcademicNodeRepository nodes,
    IAcademicReadQueries reads,
    IClassAccessService classAccess,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    AcademicLanguageContextProvider languageContext,
    ICacheGenerationStore cacheGenerations)
{
    public async Task<Result<PagedResponse<AcademicNodeSummaryResponse>>> HandleAsync(
        Guid classId, ReorderSubjectsRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!await classAccess.CanAccessClassAsync(classId, cancellationToken))
        {
            return AcademicErrors.ClassNotFound;
        }

        var outcome = await transactions.ExecuteWithOutcomeAsync<Result>(async token =>
        {
            if (!await nodes.LockClassAsync(classId, token))
            {
                return TransactionOutcome<Result>.Rollback(AcademicErrors.ClassNotFound);
            }

            var edition = await nodes.GetEditionAsync(request.EditionId, token);
            if (edition is null)
            {
                return TransactionOutcome<Result>.Rollback(AcademicErrors.EditionNotFound);
            }

            if (!edition.IsActive)
            {
                return TransactionOutcome<Result>.Rollback(AcademicErrors.EditionNotActive);
            }

            var siblings = await nodes.GetSubjectsForReorderAsync(classId, edition.Id, token);
            var byId = siblings.ToDictionary(subject => subject.Id);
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
                var subject = byId[request.Items[position - 1].Id];
                if (subject.DisplayOrder != position)
                {
                    subject.MoveTo(position);
                    moved++;
                }
            }

            if (moved == 0)
            {
                return TransactionOutcome<Result>.Rollback(Result.Success());
            }

            auditLog.Record(new AuditEvent(AcademicAuditEvents.ChildrenReordered, Domain.Audit.AuditOutcome.Success)
            {
                ActorRole = currentUser.Role,
                EntityType = AcademicAuditEvents.EntityClass,
                EntityId = classId.ToString(),
                Metadata = new Dictionary<string, object?>
                {
                    ["childKind"] = nameof(AcademicNodeKind.Subject),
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

        var languages = await languageContext.GetAsync(cancellationToken);
        var (items, total) = await reads.ListSubjectsAsync(
            new SubjectListCriteria(classId, request.EditionId, null, null, null, 1, AcademicNode.MaxChildren), cancellationToken);
        return new PagedResponse<AcademicNodeSummaryResponse>(
            items.Select(row => SubjectResponses.ToSummary(row, languages)).ToArray(), 1, AcademicNode.MaxChildren, total);
    }
}

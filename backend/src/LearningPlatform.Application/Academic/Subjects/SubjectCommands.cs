using LearningPlatform.Application.Academic.Common;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Platform.CacheGenerations;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Audit;

namespace LearningPlatform.Application.Academic.Subjects;

/// <summary>A loaded, locked subject with its class and edition, inside the write transaction.</summary>
public sealed record SubjectWriteContext(Subject Subject, Class Class, CurriculumEdition Edition, AcademicLanguageContext Languages);

/// <summary>
/// The shared write path of every subject command (L1-B §6, §10):
/// <list type="number">
/// <item>The subject's class is read and checked against <see cref="IClassAccessService"/> (out of scope or unknown:
/// <c>404 academic.subject.not_found</c>; ids from the database, never from the client).</item>
/// <item>One transaction: the class lock (all subject writes of a class run one after another), then the subject
/// WITH its translations and groups, its class and its edition (a retired edition refuses every write).</item>
/// <item>The command decides: a failure rolls back (nothing written, nothing audited); "no change" also rolls back
/// (R4: no write, no audit); a change is committed together with its audit event.</item>
/// </list>
/// </summary>
public sealed class SubjectCommands(
    ITransactionRunner transactions,
    IAcademicNodeRepository nodes,
    IAcademicReadQueries reads,
    IClassAccessService classAccess,
    AcademicLanguageContextProvider languageContext,
    ICacheGenerationStore cacheGenerations)
{
    /// <summary>Runs <paramref name="change"/>; its value says whether anything changed.</summary>
    public async Task<Result> RunAsync(
        Guid subjectId,
        Func<SubjectWriteContext, CancellationToken, Task<Result<bool>>> change,
        CancellationToken cancellationToken = default)
    {
        var languages = await languageContext.GetAsync(cancellationToken);
        var classId = await nodes.GetSubjectClassIdAsync(subjectId, cancellationToken);
        if (classId is null || !await classAccess.CanAccessClassAsync(classId.Value, cancellationToken))
        {
            return AcademicErrors.SubjectNotFound;
        }

        return await transactions.ExecuteWithOutcomeAsync<Result>(async token =>
        {
            if (!await nodes.LockClassAsync(classId.Value, token))
            {
                return TransactionOutcome<Result>.Rollback(AcademicErrors.SubjectNotFound);
            }

            var subject = await nodes.GetSubjectForUpdateAsync(subjectId, token);
            var schoolClass = await nodes.GetClassAsync(classId.Value, token);
            var edition = subject is null ? null : await nodes.GetEditionAsync(subject.EditionId, token);
            if (subject is null || schoolClass is null || edition is null)
            {
                return TransactionOutcome<Result>.Rollback(AcademicErrors.SubjectNotFound);
            }

            if (!edition.IsActive)
            {
                return TransactionOutcome<Result>.Rollback(AcademicErrors.EditionNotActive);
            }

            var outcome = await change(new SubjectWriteContext(subject, schoolClass, edition, languages), token);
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

    /// <summary>The subject's committed state for the response.</summary>
    public async Task<Result<AcademicNodeDetailResponse>> DetailAsync(Guid subjectId, CancellationToken cancellationToken = default)
    {
        var row = await reads.GetSubjectAsync(subjectId, cancellationToken);
        if (row is null || !await classAccess.CanAccessClassAsync(row.ClassId, cancellationToken))
        {
            return AcademicErrors.SubjectNotFound;
        }

        return SubjectResponses.ToDetail(row, await languageContext.GetAsync(cancellationToken));
    }

    /// <summary>Runs the change and answers with the committed detail.</summary>
    public async Task<Result<AcademicNodeDetailResponse>> RunAndDescribeAsync(
        Guid subjectId,
        Func<SubjectWriteContext, CancellationToken, Task<Result<bool>>> change,
        CancellationToken cancellationToken = default)
    {
        var outcome = await RunAsync(subjectId, change, cancellationToken);
        return outcome.IsFailure ? outcome.Error! : await DetailAsync(subjectId, cancellationToken);
    }
}

/// <summary>Audit events of subject writes (<see cref="AcademicAuditEvents"/>).</summary>
public static class SubjectAudit
{
    public static AuditEvent Event(string action, Subject subject, string? actorRole) =>
        new(action, AuditOutcome.Success)
        {
            ActorRole = actorRole,
            EntityType = AcademicAuditEvents.EntitySubject,
            EntityId = subject.Id.ToString(),
            Metadata = new Dictionary<string, object?>
            {
                ["kind"] = nameof(AcademicNodeKind.Subject),
                ["classId"] = subject.ClassId,
                ["editionId"] = subject.EditionId,
            },
        };

    public static Dictionary<string, object?> FromTo(object? from, object? to) => new() { ["from"] = from, ["to"] = to };

    public static string[] GroupNames(IEnumerable<SubjectGroup> groups) => groups.Order().Select(group => group.ToString()).ToArray();

    public static AuditEvent StatusChange(string action, Subject subject, NodeStatus from, string? actorRole) =>
        Event(action, subject, actorRole) with
        {
            Changes = new Dictionary<string, object?> { ["status"] = FromTo(from.ToString(), subject.Status.ToString()) },
        };
}

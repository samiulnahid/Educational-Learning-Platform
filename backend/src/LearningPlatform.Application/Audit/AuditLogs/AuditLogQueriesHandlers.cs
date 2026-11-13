using FluentValidation;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Paging;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Contracts.Audit;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Audit.AuditLogs;

/// <summary>
/// Who may read the audit log (S2.3, decision D1): SuperAdmin only. The endpoints require the non-delegable
/// <c>audit.read</c>; the handlers check the caller's role again, so a misconfigured policy still reveals nothing.
/// Reading the log is not itself audited in S2.
/// </summary>
public static class AuditLogAccess
{
    public static readonly Error Forbidden =
        Error.Forbidden(ErrorCodes.Forbidden, "You do not have permission to perform this action.");

    public static readonly Error InvalidCursor =
        Error.Validation(AuditErrorCodes.CursorInvalid, "The cursor is not valid for this query.");

    public static readonly Error NotFound =
        Error.NotFound(AuditErrorCodes.LogNotFound, "The audit event was not found.");

    public static bool MayRead(string? callerRole) => string.Equals(callerRole, SystemRoles.SuperAdmin, StringComparison.Ordinal);
}

/// <summary>
/// The audit-log query (S2.3, decision D4): page size 1–100; an exact, well-formed action code; outcome
/// <c>Success</c>/<c>Failure</c>; a non-empty actor id; entity type and id within their stored lengths, an entity
/// id only together with its type; UTC times with <c>from ≤ to</c>; a bounded cursor. Everything else is
/// <c>400 validation.failed</c>. Messages are FluentValidation's built-in, localized texts and never echo values.
/// </summary>
internal sealed class AuditLogListRequestValidator : AbstractValidator<AuditLogListRequest>
{
    public const int CursorMaxLength = 2048;

    public AuditLogListRequestValidator()
    {
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
        RuleFor(request => request.Action).Must(AuditEvent.IsValidAction).When(request => request.Action is not null);
        RuleFor(request => request.Outcome)
            .Must(outcome => Enum.GetNames<AuditOutcome>().Contains(outcome, StringComparer.Ordinal))
            .When(request => request.Outcome is not null);
        RuleFor(request => request.ActorUserId).NotEqual(Guid.Empty).When(request => request.ActorUserId is not null);
        RuleFor(request => request.EntityType)
            .NotEmpty()
            .MaximumLength(AuditLog.EntityTypeMaxLength)
            .When(request => request.EntityType is not null);
        RuleFor(request => request.EntityId)
            .NotEmpty()
            .MaximumLength(AuditLog.EntityIdMaxLength)
            .When(request => request.EntityId is not null);
        RuleFor(request => request.EntityType)
            .NotNull()
            .When(request => request.EntityId is not null);
        RuleFor(request => request.From)
            .Must(from => from!.Value.Offset == TimeSpan.Zero)
            .When(request => request.From is not null);
        RuleFor(request => request.To)
            .Must(to => to!.Value.Offset == TimeSpan.Zero)
            .When(request => request.To is not null);
        RuleFor(request => request.To)
            .Must((request, to) => request.From <= to)
            .When(request => request.From is not null && request.To is not null);
        RuleFor(request => request.Cursor)
            .NotEmpty()
            .MaximumLength(CursorMaxLength)
            .When(request => request.Cursor is not null);
    }
}

/// <summary>
/// <c>GET /api/v1/audit-logs</c> (S2.3): newest first (<c>occurred_at DESC, id DESC</c>), summary fields only, with
/// an integrity-protected cursor bound to the filters and limited to <see cref="AuditLogCursor.Lifetime"/>.
/// </summary>
public sealed class ListAuditLogsHandler(
    IAuditLogReadQueries queries,
    IAuditCursorProtector cursors,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
{
    public async Task<Result<AuditLogPageResponse>> HandleAsync(AuditLogListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!AuditLogAccess.MayRead(currentUser.Role))
        {
            return AuditLogAccess.Forbidden;
        }

        // The validator already accepted the request; this only produces the typed filter.
        var filter = new AuditLogFilter(
            request.Action,
            request.Outcome is null ? null : Enum.Parse<AuditOutcome>(request.Outcome),
            request.ActorUserId,
            request.EntityType,
            request.EntityId,
            request.From,
            request.To);
        var fingerprint = AuditLogCursor.FingerprintOf(filter);
        var now = timeProvider.GetUtcNow();

        AuditLogPosition? after = null;
        if (request.Cursor is { } presented)
        {
            if (!cursors.TryUnprotect(presented, out var payload)
                || !AuditLogCursor.TryParse(payload, out var cursor)
                || !cursor.IsValidFor(fingerprint, now))
            {
                return AuditLogAccess.InvalidCursor;
            }

            after = cursor.Position;
        }

        var rows = await queries.ListAsync(new AuditLogQuery(filter, after, request.PageSize + 1), cancellationToken);
        var items = rows.Take(request.PageSize).ToArray();
        string? next = null;
        if (rows.Count > request.PageSize)
        {
            var last = items[^1];
            next = cursors.Protect(new AuditLogCursor(new AuditLogPosition(last.OccurredAt, last.Id), fingerprint, now).Serialize());
        }

        return new AuditLogPageResponse(items, next, request.PageSize);
    }
}

/// <summary>
/// <c>GET /api/v1/audit-logs/{id}</c> (S2.3): every field, with email addresses in <c>changes</c> and
/// <c>metadata</c> masked (decision D1); <c>404 audit.log.not_found</c> otherwise.
/// </summary>
public sealed class GetAuditLogHandler(IAuditLogReadQueries queries, ICurrentUser currentUser)
{
    public async Task<Result<AuditLogDetailResponse>> HandleAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (!AuditLogAccess.MayRead(currentUser.Role))
        {
            return AuditLogAccess.Forbidden;
        }

        var row = await queries.GetAsync(id, cancellationToken);
        if (row is null)
        {
            return AuditLogAccess.NotFound;
        }

        return new AuditLogDetailResponse(
            row.Id,
            row.OccurredAt,
            row.Action,
            row.Outcome.ToString(),
            row.ActorUserId,
            row.ActorRole,
            row.EntityType,
            row.EntityId,
            row.IpAddress,
            row.UserAgent,
            row.CorrelationId,
            AuditEmailMasking.MaskJson(row.Changes),
            AuditEmailMasking.MaskJson(row.Metadata));
    }
}

using FluentValidation;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Identity.Roles;
using LearningPlatform.Application.Identity.Users;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.ClassAccess;

/// <summary>Errors of class-access management (S4.3).</summary>
public static class ClassAccessErrors
{
    public static readonly Error SuperAdminImplicit =
        Error.BusinessRule(IdentityErrorCodes.ClassAccessSuperAdminImplicit, "SuperAdmin has every class; its class access is not managed.");

    public static readonly Error RoleNotEligible =
        Error.BusinessRule(IdentityErrorCodes.ClassAccessRoleNotEligible, "This account's role cannot hold class access.");
}

/// <summary>The rules shared by the class-access handlers and the <c>/me</c> Student fields (S4.3).</summary>
public static class ClassAccessManagement
{
    /// <summary>Only SuperAdmin manages class access in S4 (S4-D2, OB-2); the endpoints also require the permission.</summary>
    public static bool MayManage(string? callerRole) => string.Equals(callerRole, SystemRoles.SuperAdmin, StringComparison.Ordinal);

    /// <summary>
    /// The refusal for a target role, or <c>null</c> for an eligible one: SuperAdmin has every class without rows
    /// (constraint 4); AcademicAdmin and Marketing hold assignments; Students hold approved access; nothing else.
    /// </summary>
    public static Error? CheckTargetRole(Guid roleId) =>
        roleId == SystemRoles.SuperAdminId ? ClassAccessErrors.SuperAdminImplicit
        : UserClassAccess.IsAssignableRole(roleId) || roleId == SystemRoles.StudentId ? null
        : ClassAccessErrors.RoleNotEligible;

    /// <summary>The given classes in grade order (the canonical <see cref="AcademicReferenceData.Classes"/> order).</summary>
    public static IReadOnlyList<Guid> InGradeOrder(IEnumerable<Guid> classIds)
    {
        var set = classIds.ToHashSet();
        return AcademicReferenceData.Classes.Where(schoolClass => set.Contains(schoolClass.Id)).Select(schoolClass => schoolClass.Id).ToArray();
    }

    internal static string RoleName(Guid roleId) => SystemRoles.All.Single(role => role.Id == roleId).Name;

    /// <summary>
    /// The response for an eligible account (S4.3; S4.4 owner decisions D-1, D-2): the stored classes, the classes they give
    /// now, decided by the class-scope rules of S4.2 (<see cref="ClassScopeRules"/>: the role's basis and the account state;
    /// nothing new), and for a Student its declared and primary class as stored.
    /// </summary>
    public static UserClassAccessResponse ToResponse(
        Guid userId, Guid roleId, ClassAccessAccount account, Guid? declaredClassId, Guid? primaryClassId, DateTimeOffset now)
    {
        var role = RoleName(roleId);
        var scope = ClassScopeRules.Resolve(ClassScopeRules.BasisFor(role), account, now);
        return new UserClassAccessResponse(
            userId,
            role,
            InGradeOrder(account.ClassIds),
            scope.AllClasses ? [] : InGradeOrder(scope.ClassIds),
            roleId == SystemRoles.StudentId ? new StudentClassProfileResponse(declaredClassId, primaryClassId) : null);
    }
}

/// <summary>
/// The class-access body (S4.3): a list (possibly empty) of at most as many entries as there are canonical classes, each a
/// canonical class id, without duplicates. Everything else is <c>400 validation.failed</c>. Messages are FluentValidation's
/// built-in, localized texts and never echo the values.
/// </summary>
internal sealed class ReplaceClassAccessRequestValidator : AbstractValidator<ReplaceClassAccessRequest>
{
    public ReplaceClassAccessRequestValidator()
    {
        RuleFor(request => request.ClassIds).NotNull();

        When(request => request.ClassIds is not null, () =>
        {
            RuleFor(request => request.ClassIds!)
                .Must(classIds => classIds.Count <= AcademicReferenceData.Classes.Count)
                .DependentRules(() =>
                {
                    RuleForEach(request => request.ClassIds!)
                        .NotEmpty()
                        .Must(classId => AcademicReferenceData.Classes.Any(schoolClass => schoolClass.Id == classId));
                    RuleFor(request => request.ClassIds!)
                        .Must(classIds => classIds.Distinct().Count() == classIds.Count);
                });
        });
    }
}

/// <summary>
/// <c>GET /api/v1/users/{id}/class-access</c> (S4.3). The endpoint requires <c>users.manage-class-access</c> (SuperAdmin
/// only); the handler checks the caller again (defence in depth, <c>403</c>). <c>404 identity.user.not_found</c> for an
/// unknown or deleted account; <c>422 identity.class_access.superadmin_implicit</c> for a SuperAdmin account. Not audited
/// (reads are not).
/// </summary>
public sealed class GetUserClassAccessHandler(IClassAccessManagementReadQueries reads, ICurrentUser currentUser, TimeProvider timeProvider)
{
    public async Task<Result<UserClassAccessResponse>> HandleAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (!ClassAccessManagement.MayManage(currentUser.Role))
        {
            return RoleManagement.Forbidden;
        }

        var stored = await reads.GetStoredAsync(userId, cancellationToken);
        if (stored is null)
        {
            return GetUserHandler.NotFound;
        }

        if (ClassAccessManagement.CheckTargetRole(stored.RoleId) is { } refused)
        {
            return refused;
        }

        return ClassAccessManagement.ToResponse(
            userId, stored.RoleId, stored.Account, stored.DeclaredClassId, stored.PrimaryClassId, timeProvider.GetUtcNow());
    }
}

/// <summary>
/// <c>PUT /api/v1/users/{id}/class-access</c> (S4.3; S4-D2, S4-D3R, S4-D10, S4-D11, owner decisions D-B and D-D). The
/// endpoint requires <c>users.manage-class-access</c> (SuperAdmin only, never delegable); the request was validated
/// before. The new set replaces the stored set:
/// <list type="number">
/// <item>Without a database: the caller must be SuperAdmin (defence in depth, <c>403</c>).</item>
/// <item>One transaction: lock the target's user row (<c>404</c> when unknown or deleted) and read its role from the
/// database, never from the request: SuperAdmin is <c>422 identity.class_access.superadmin_implicit</c> (also for the
/// caller's own account), any other ineligible role <c>422 identity.class_access.role_not_eligible</c>.</item>
/// <item>AcademicAdmin and Marketing: the added classes are inserted and the removed ones deleted
/// (<c>identity.class_access_changed</c>). Student: added classes are approved (a new row, or the revoked row approved
/// again) and removed ones revoked, keeping the row; revoking the primary class clears it in the same transaction
/// (<c>identity.student_class_access_changed</c>).</item>
/// <item>Nothing to change: roll back, so there is no write and no audit row; <c>200</c> with the stored set.</item>
/// </list>
/// The account's status is not checked (owner decision D-D): an inactive account keeps or receives stored access, which
/// gives no class scope until it is usable again (S4-D11, S4-D16). The change applies from the account's next request
/// (S4-D8). The response is the state this request committed, not a later read: the stored classes, the classes they give now
/// (the class-scope rules of S4.2 applied to the locked account, owner decision D-2) and, for a Student, the declared and
/// primary class (D-1; a primary class cleared by this request shows as <c>null</c>).
/// </summary>
public sealed class ReplaceUserClassAccessHandler(
    ITransactionRunner transactions,
    IClassAccessRepository repository,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
{
    public const string StaffAuditAction = "identity.class_access_changed";

    public const string StudentAuditAction = "identity.student_class_access_changed";

    public async Task<Result<UserClassAccessResponse>> HandleAsync(Guid userId, ReplaceClassAccessRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.ClassIds);
        if (!ClassAccessManagement.MayManage(currentUser.Role) || currentUser.UserId is not { } actorId)
        {
            return RoleManagement.Forbidden;
        }

        var requested = request.ClassIds.ToHashSet();
        if (requested.Any(classId => !AcademicReferenceData.Classes.Any(schoolClass => schoolClass.Id == classId)))
        {
            // Unknown classes are refused by validation; this keeps the handler safe when called directly.
            return Error.Validation(ErrorCodes.ValidationFailed, "One or more classes do not exist.");
        }

        UserClassAccessResponse? response = null;
        var changed = await transactions.ExecuteWithOutcomeAsync<Result>(async token =>
        {
            var target = await repository.LockTargetAsync(userId, token);
            if (target is null)
            {
                return TransactionOutcome<Result>.Rollback(GetUserHandler.NotFound);
            }

            if (ClassAccessManagement.CheckTargetRole(target.RoleId) is { } refused)
            {
                return TransactionOutcome<Result>.Rollback(refused);
            }

            var now = timeProvider.GetUtcNow();
            var (audit, profile) = target.RoleId == SystemRoles.StudentId
                ? await ReplaceStudentAccessAsync(target, requested, actorId, now, token)
                : (await ReplaceStaffAssignmentsAsync(target, requested, actorId, now, token), null);

            // The response is the state this request leaves (S4.4: effective classes, declared and primary class), built
            // from the locked account, never a later read.
            response = ClassAccessManagement.ToResponse(
                target.UserId,
                target.RoleId,
                new ClassAccessAccount(target.Status, target.SuspendedUntil, IsDeleted: false, target.EmailConfirmed, requested.ToArray()),
                profile?.DeclaredClassId,
                profile?.PrimaryClassId,
                now);
            if (audit is null)
            {
                // Nothing changes, so nothing is written and nothing is audited.
                return TransactionOutcome<Result>.Rollback(Result.Success());
            }

            auditLog.Record(audit);
            return TransactionOutcome<Result>.Commit(Result.Success());
        }, cancellationToken);

        if (changed.IsFailure)
        {
            return changed.Error!;
        }

        return response!;
    }

    private async Task<AuditEvent?> ReplaceStaffAssignmentsAsync(
        ClassAccessTarget target, HashSet<Guid> requested, Guid actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var stored = await repository.GetStaffAssignmentsAsync(target.UserId, cancellationToken);
        var storedIds = stored.Select(assignment => assignment.ClassId).ToHashSet();
        var added = ClassAccessManagement.InGradeOrder(requested.Where(classId => !storedIds.Contains(classId)));
        var removed = stored.Where(assignment => !requested.Contains(assignment.ClassId)).ToArray();
        if (added.Count == 0 && removed.Length == 0)
        {
            return null;
        }

        foreach (var classId in added)
        {
            repository.AddStaffAssignment(new UserClassAccess(target.UserId, target.RoleId, classId, actorId, now));
        }

        foreach (var assignment in removed)
        {
            repository.RemoveStaffAssignment(assignment);
        }

        return Event(StaffAuditAction, target, new Dictionary<string, object?>
        {
            ["added"] = Texts(added),
            ["removed"] = Texts(ClassAccessManagement.InGradeOrder(removed.Select(assignment => assignment.ClassId))),
        });
    }

    private async Task<(AuditEvent? Audit, StudentProfile? Profile)> ReplaceStudentAccessAsync(
        ClassAccessTarget target, HashSet<Guid> requested, Guid actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var rows = await repository.GetStudentAccessAsync(target.UserId, cancellationToken);
        var profile = await repository.GetStudentProfileAsync(target.UserId, cancellationToken);
        var toApprove = ClassAccessManagement.InGradeOrder(requested.Where(classId => !rows.Any(row => row.ClassId == classId && row.IsApproved)));
        var toRevoke = rows.Where(row => row.IsApproved && !requested.Contains(row.ClassId)).ToArray();
        if (toApprove.Count == 0 && toRevoke.Length == 0)
        {
            return (null, profile);
        }

        foreach (var classId in toApprove)
        {
            if (rows.SingleOrDefault(row => row.ClassId == classId) is { } revoked)
            {
                revoked.Approve(actorId, now); // one row per Student and class: reused, history in the audit log
            }
            else
            {
                repository.AddStudentAccess(new StudentClassAccess(target.UserId, classId, actorId, now));
            }
        }

        var primaryCleared = false;
        if (toRevoke.Length > 0)
        {
            var primaryBefore = profile?.PrimaryClassId;
            foreach (var row in toRevoke)
            {
                row.Revoke(actorId, now, profile); // clears the primary class when it is this class (OB-4)
            }

            primaryCleared = primaryBefore is not null && profile!.PrimaryClassId is null;
        }

        var audit = Event(StudentAuditAction, target, new Dictionary<string, object?>
        {
            ["approved"] = Texts(toApprove),
            ["revoked"] = Texts(ClassAccessManagement.InGradeOrder(toRevoke.Select(row => row.ClassId))),
        });
        return (audit with { Metadata = new Dictionary<string, object?>(audit.Metadata!) { ["primaryClassCleared"] = primaryCleared } }, profile);
    }

    private AuditEvent Event(string action, ClassAccessTarget target, IReadOnlyDictionary<string, object?> changes) =>
        new(action, AuditOutcome.Success)
        {
            ActorRole = currentUser.Role,
            EntityType = "user",
            EntityId = target.UserId.ToString(),
            Changes = changes,
            Metadata = new Dictionary<string, object?> { ["role"] = ClassAccessManagement.RoleName(target.RoleId) },
        };

    private static string[] Texts(IEnumerable<Guid> classIds) => classIds.Select(classId => classId.ToString()).ToArray();
}

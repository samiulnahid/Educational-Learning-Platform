using FluentValidation;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Roles.UpdateRolePermissions;

/// <summary>Errors of the role permission update (approved R3).</summary>
public static class RolePermissionErrors
{
    public static readonly Error RoleNotFound =
        Error.NotFound(IdentityErrorCodes.RoleNotFound, "The role was not found.");

    public static readonly Error SuperAdminProtected =
        Error.BusinessRule(IdentityErrorCodes.RoleSuperAdminProtected, "SuperAdmin always holds every permission; its permissions cannot be changed.");

    public static readonly Error NotEditable =
        Error.BusinessRule(IdentityErrorCodes.RoleNotEditable, "The permissions of this role cannot be changed.");

    public static readonly Error PermissionNotDelegable =
        Error.BusinessRule(IdentityErrorCodes.RolePermissionNotDelegable, "One or more permissions can be held only by SuperAdmin.");

    public static readonly Error PermissionNotDelegableToRole =
        Error.BusinessRule(IdentityErrorCodes.RolePermissionNotDelegableToRole, "One or more permissions cannot be granted to this role.");
}

/// <summary>
/// The update body (S2.1c, R3): a list (possibly empty) of at most as many entries as the catalog has, each a known
/// catalog code (exact, case-sensitive), without duplicates. Everything else is <c>400 validation.failed</c>.
/// Whether a known code may be granted is a business rule of the handler (<c>422</c>), not validation. Messages are
/// FluentValidation's built-in, localized texts and never echo the values.
/// </summary>
internal sealed class UpdateRolePermissionsRequestValidator : AbstractValidator<UpdateRolePermissionsRequest>
{
    public UpdateRolePermissionsRequestValidator()
    {
        RuleFor(request => request.Permissions).NotNull();

        When(request => request.Permissions is not null, () =>
        {
            RuleFor(request => request.Permissions!)
                .Must(codes => codes.Count <= Permissions.All.Count)
                .DependentRules(() =>
                {
                    RuleForEach(request => request.Permissions!)
                        .NotEmpty()
                        .Must(code => Permissions.All.Contains(code, StringComparer.Ordinal));
                    RuleFor(request => request.Permissions!)
                        .Must(codes => codes.Distinct(StringComparer.Ordinal).Count() == codes.Count);
                });
        });
    }
}

/// <summary>
/// <c>PUT /api/v1/roles/{id}/permissions</c> (S2.1c; decisions 2, 3, N3–N5, R1, R3, R4). The endpoint requires
/// <c>roles.manage</c> (SuperAdmin only); the request was validated before. The new set replaces the stored set:
/// <list type="number">
/// <item>Without a database: the caller must be SuperAdmin (defence in depth); the role must exist (<c>404</c>),
/// must not be SuperAdmin (<c>422 identity.role.superadmin_protected</c>) and must be AcademicAdmin or Marketing
/// (<c>422 identity.role.not_editable</c>); every requested code must be delegable
/// (<c>422 identity.role.permission_not_delegable</c>, also for <c>audit.read</c>, R1) and delegable to this role
/// under the per-role policy (<c>422 identity.role.permission_not_delegable_to_role</c>, OB-59: for example
/// <c>academic.manage</c> for Marketing). A refusal changes nothing.</item>
/// <item>One transaction: take the role's advisory lock, so concurrent updates of the role are serialized; read the
/// stored set; compute the added and removed codes.</item>
/// <item>Nothing to change (R4): roll back, so there is no write and no audit row; <c>200</c> with the current set.</item>
/// <item>Otherwise stage the grants and removals and the audit event <c>identity.role_permissions_changed</c>
/// (entity <c>role</c>, the added and removed codes) and commit them together.</item>
/// </list>
/// The response is the set this request committed (on no change, the stored set, which equals it), not a later read,
/// so a concurrent update never shows up in another request's response. The change applies to every session of the
/// role on its next request (decision 5). SuperAdmin cannot grant
/// anything to its own role, and nobody else can call this endpoint, so no one can grant themselves a permission.
/// </summary>
public sealed class UpdateRolePermissionsHandler(
    ITransactionRunner transactions,
    IRolePermissionRepository mappings,
    IAuditLog auditLog,
    ICurrentUser currentUser)
{
    public const string AuditAction = "identity.role_permissions_changed";

    public async Task<Result<RoleResponse>> HandleAsync(Guid roleId, UpdateRolePermissionsRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Permissions);
        if (!RoleManagement.MayManage(currentUser.Role))
        {
            return RoleManagement.Forbidden;
        }

        var role = SystemRoles.All.SingleOrDefault(candidate => candidate.Id == roleId);
        if (role is null)
        {
            return RolePermissionErrors.RoleNotFound;
        }

        if (role.Id == SystemRoles.SuperAdminId)
        {
            return RolePermissionErrors.SuperAdminProtected;
        }

        if (!RolePermission.IsAssignableRole(role.Id))
        {
            return RolePermissionErrors.NotEditable;
        }

        var requested = request.Permissions.ToHashSet(StringComparer.Ordinal);
        var requestedEntries = Permissions.Catalog.Where(entry => requested.Contains(entry.Code)).ToArray();
        if (requestedEntries.Length != requested.Count)
        {
            // Unknown codes are refused by validation; this keeps the handler safe when called directly.
            return RolePermissionErrors.PermissionNotDelegable;
        }

        if (requestedEntries.Any(entry => !entry.IsDelegable))
        {
            return RolePermissionErrors.PermissionNotDelegable;
        }

        if (requestedEntries.Any(entry => !entry.IsDelegableTo(role.Id)))
        {
            return RolePermissionErrors.PermissionNotDelegableToRole;
        }

        var updated = await transactions.ExecuteWithOutcomeAsync<Result>(async token =>
        {
            if (!await mappings.LockRoleAsync(role.Id, token))
            {
                return TransactionOutcome<Result>.Rollback(RolePermissionErrors.RoleNotFound);
            }

            var stored = (await mappings.GetStoredCodesAsync(role.Id, token)).ToHashSet(StringComparer.Ordinal);
            var added = requestedEntries.Where(entry => !stored.Contains(entry.Code)).ToArray();
            var removed = Permissions.Catalog.Where(entry => stored.Contains(entry.Code) && !requested.Contains(entry.Code)).ToArray();
            if (added.Length == 0 && removed.Length == 0)
            {
                // R4: nothing changes, so nothing is written and nothing is audited.
                return TransactionOutcome<Result>.Rollback(Result.Success());
            }

            foreach (var entry in added)
            {
                mappings.Grant(role.Id, entry.Id);
            }

            foreach (var entry in removed)
            {
                mappings.Revoke(role.Id, entry.Id);
            }

            auditLog.Record(new AuditEvent(AuditAction, AuditOutcome.Success)
            {
                ActorRole = currentUser.Role,
                EntityType = "role",
                EntityId = role.Id.ToString(),
                Changes = new Dictionary<string, object?>
                {
                    ["added"] = added.Select(entry => entry.Code).ToArray(),
                    ["removed"] = removed.Select(entry => entry.Code).ToArray(),
                },
                Metadata = new Dictionary<string, object?> { ["role"] = role.Name },
            });
            return TransactionOutcome<Result>.Commit(Result.Success());
        }, cancellationToken);

        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        return RoleManagement.ToResponse(role.Id, role.Name, requestedEntries.Select(entry => entry.Code));
    }
}

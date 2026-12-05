using FluentValidation;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Bootstrap.BootstrapSuperAdmin;

/// <summary>
/// Creates the first SuperAdmin, once (decision D9). In one transaction it takes the SuperAdmin role's advisory lock
/// (backend-architecture.md section 8.1.15), refuses when any SuperAdmin exists, creates the account through Identity
/// (password policy, hashing, confirmed email) and records the audit event. The account and its success event are
/// committed together. A refused attempt creates no account; its failure event is still committed. Credentials never
/// reach the audit record.
/// </summary>
public sealed class BootstrapSuperAdminHandler(
    IValidator<BootstrapSuperAdminCommand> validator,
    ITransactionRunner transactions,
    IUserAccountService accounts,
    IAuditLog auditLog)
{
    public const string SucceededAction = "identity.superadmin_bootstrapped";
    public const string RefusedAction = "identity.superadmin_bootstrap_refused";
    public const string Source = "bootstrap-superadmin";

    public async Task<Result<Guid>> HandleAsync(BootstrapSuperAdminCommand command, CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Error.Validation(
                IdentityErrorCodes.BootstrapInvalidConfiguration,
                string.Join(" ", validation.Errors.Select(error => error.ErrorMessage).Distinct()));
        }

        return await transactions.ExecuteAsync(async token =>
        {
            if (await accounts.LockAndCheckSuperAdminExistsAsync(token))
            {
                auditLog.Record(Refused(IdentityErrorCodes.SuperAdminExists));
                return Result.Failure<Guid>(Error.Conflict(
                    IdentityErrorCodes.SuperAdminExists,
                    "A SuperAdmin account already exists. The bootstrap runs only once."));
            }

            var email = command.Email.Trim();
            var created = await accounts.CreateWithPasswordAsync(
                new NewUserAccount(
                    email,
                    command.FullName.Trim(),
                    SystemRoles.SuperAdminId,
                    string.IsNullOrWhiteSpace(command.PreferredLanguage) ? null : command.PreferredLanguage.Trim(),
                    EmailConfirmed: true),
                command.Password,
                token);

            if (created.IsFailure)
            {
                auditLog.Record(Refused(created.Error!.Code));
                return created;
            }

            auditLog.Record(new AuditEvent(SucceededAction, AuditOutcome.Success)
            {
                EntityType = "user",
                EntityId = created.Value.ToString(),
                Changes = new Dictionary<string, object?>
                {
                    ["email"] = email,
                    ["role"] = SystemRoles.SuperAdmin,
                    ["emailConfirmed"] = true,
                },
                Metadata = new Dictionary<string, object?> { ["source"] = Source },
            });
            return created;
        }, cancellationToken);
    }

    private static AuditEvent Refused(string reason) => new(RefusedAction, AuditOutcome.Failure)
    {
        EntityType = "user",
        Metadata = new Dictionary<string, object?> { ["source"] = Source, ["reason"] = reason },
    };
}

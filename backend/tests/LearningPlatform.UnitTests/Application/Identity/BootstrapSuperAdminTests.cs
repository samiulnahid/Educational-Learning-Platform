using LearningPlatform.UnitTests.TestSupport;
using FluentValidation;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.Bootstrap.BootstrapSuperAdmin;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Application.Identity;

public sealed class BootstrapSuperAdminTests
{
    private const string Password = "a-long-enough-password-0042";

    private static readonly BootstrapSuperAdminCommand ValidCommand = new("admin@example.com", "Ada Lovelace", Password, "bn");

    [Fact]
    public void Command_ToString_NeverContainsThePasswordAndMasksTheEmail()
    {
        var text = ValidCommand.ToString();

        Assert.DoesNotContain(Password, text, StringComparison.Ordinal);
        Assert.DoesNotContain("admin@example.com", text, StringComparison.Ordinal);
        Assert.Contains("a***@example.com", text, StringComparison.Ordinal);
        Assert.Contains("[redacted]", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "Ada", Password, null)]
    [InlineData("not-an-email", "Ada", Password, null)]
    [InlineData("admin@example.com", "", Password, null)]
    [InlineData("admin@example.com", "Ada", "", null)]
    [InlineData("admin@example.com", "Ada", Password, "fr")]
    public void Validator_InvalidConfiguration_FailsWithoutEchoingThePassword(string email, string fullName, string password, string? language)
    {
        var result = Validator().Validate(new BootstrapSuperAdminCommand(email, fullName, password, language));

        Assert.False(result.IsValid);
        Assert.All(result.Errors, error => Assert.DoesNotContain(Password, error.ErrorMessage, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("en")]
    public void Validator_ValidConfiguration_Passes(string? language)
    {
        Assert.True(Validator().Validate(ValidCommand with { PreferredLanguage = language }).IsValid);
    }

    [Fact]
    public async Task Handle_InvalidConfiguration_TouchesNothing()
    {
        var (handler, accounts, audit, transactions) = Create(superAdminExists: false);

        var result = await handler.HandleAsync(ValidCommand with { Email = "" });

        Assert.Equal(IdentityErrorCodes.BootstrapInvalidConfiguration, result.Error!.Code);
        Assert.Equal(0, transactions.Runs);
        Assert.Empty(audit.Events);
        Assert.Empty(accounts.Created);
    }

    [Fact]
    public async Task Handle_SuperAdminExists_RecordsAFailureEventAndCreatesNothing()
    {
        var (handler, accounts, audit, _) = Create(superAdminExists: true);

        var result = await handler.HandleAsync(ValidCommand);

        Assert.Equal(IdentityErrorCodes.SuperAdminExists, result.Error!.Code);
        Assert.Empty(accounts.Created);
        var auditEvent = Assert.Single(audit.Events);
        Assert.Equal((BootstrapSuperAdminHandler.RefusedAction, AuditOutcome.Failure), (auditEvent.Action, auditEvent.Outcome));
        Assert.Equal(IdentityErrorCodes.SuperAdminExists, auditEvent.Metadata!["reason"]);
        Assert.True(audit.AllInsideTransaction);
    }

    [Fact]
    public async Task Handle_AccountRejected_RecordsAFailureEventWithTheReasonOnly()
    {
        var (handler, accounts, audit, _) = Create(
            superAdminExists: false,
            createResult: Error.Validation(IdentityErrorCodes.AccountInvalid, "The password must be at least 10 characters long."));

        var result = await handler.HandleAsync(ValidCommand);

        Assert.Equal(IdentityErrorCodes.AccountInvalid, result.Error!.Code);
        var auditEvent = Assert.Single(audit.Events);
        Assert.Equal(AuditOutcome.Failure, auditEvent.Outcome);
        Assert.Equal(IdentityErrorCodes.AccountInvalid, auditEvent.Metadata!["reason"]);
        AssertNoPassword(auditEvent);
    }

    [Fact]
    public async Task Handle_NoSuperAdmin_CreatesAConfirmedSuperAdminAndOneSuccessEventInTheSameTransaction()
    {
        var userId = Guid.NewGuid();
        var (handler, accounts, audit, transactions) = Create(superAdminExists: false, createResult: userId);

        var result = await handler.HandleAsync(ValidCommand with { Email = "  admin@example.com " });

        Assert.Equal(userId, result.Value);
        Assert.Equal(1, transactions.Runs);
        var (account, password) = Assert.Single(accounts.Created);
        Assert.Equal(new NewUserAccount("admin@example.com", "Ada Lovelace", SystemRoles.SuperAdminId, "bn", EmailConfirmed: true), account);
        Assert.Equal(Password, password);
        var auditEvent = Assert.Single(audit.Events);
        Assert.Equal((BootstrapSuperAdminHandler.SucceededAction, AuditOutcome.Success), (auditEvent.Action, auditEvent.Outcome));
        Assert.Equal(userId.ToString(), auditEvent.EntityId);
        Assert.Equal("admin@example.com", auditEvent.Changes!["email"]);
        Assert.Equal(SystemRoles.SuperAdmin, auditEvent.Changes["role"]);
        AssertNoPassword(auditEvent);
        Assert.True(audit.AllInsideTransaction);
        Assert.True(accounts.LockedBeforeCreate);
    }

    private static void AssertNoPassword(AuditEvent auditEvent)
    {
        var stored = AuditRedactor.ToJson(auditEvent.Changes) + AuditRedactor.ToJson(auditEvent.Metadata) + auditEvent;
        Assert.DoesNotContain(Password, stored, StringComparison.Ordinal);
    }

    private static IValidator<BootstrapSuperAdminCommand> Validator() => new BootstrapSuperAdminCommandValidator();

    private static (BootstrapSuperAdminHandler Handler, FakeAccounts Accounts, FakeAuditLog Audit, FakeTransactionRunner Transactions) Create(
        bool superAdminExists,
        Result<Guid>? createResult = null)
    {
        var transactions = new FakeTransactionRunner();
        var accounts = new FakeAccounts(superAdminExists, createResult ?? Guid.NewGuid(), transactions);
        var audit = new FakeAuditLog(transactions);
        return (new BootstrapSuperAdminHandler(Validator(), transactions, accounts, audit), accounts, audit, transactions);
    }

    private sealed class FakeAccounts(bool superAdminExists, Result<Guid> createResult, FakeTransactionRunner transactions) : IUserAccountService
    {
        private bool _locked;

        public List<(NewUserAccount Account, string Password)> Created { get; } = [];

        public bool LockedBeforeCreate { get; private set; }

        public Task<bool> LockAndCheckSuperAdminExistsAsync(CancellationToken cancellationToken = default)
        {
            Assert.True(transactions.Active, "The SuperAdmin check must run inside the transaction.");
            _locked = true;
            return Task.FromResult(superAdminExists);
        }

        public Task<Result<Guid>> CreateWithPasswordAsync(NewUserAccount account, string password, CancellationToken cancellationToken = default)
        {
            Assert.True(transactions.Active, "Accounts must be created inside the transaction.");
            LockedBeforeCreate = _locked;
            if (createResult.IsSuccess)
            {
                transactions.Stage(() => Created.Add((account, password)));
            }

            return Task.FromResult(createResult);
        }

        public Task<bool> SetPreferredLanguageAsync(Guid userId, string? languageCode, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Not used by the bootstrap.");

        public Task<PasswordResetAccount?> LockForPasswordResetAsync(string email, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PasswordResetAccount?> LockForPasswordResetAsync(Guid userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<Guid>> CreateInvitedAsync(NewUserAccount account, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<InvitationAccount?> LockForInvitationAsync(Guid userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result> AcceptInvitationAsync(Guid userId, string password, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<StatusChangeAccount?> LockForStatusChangeAsync(Guid userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> LockAndCountOtherActiveSuperAdminsAsync(Guid exceptUserId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ChangeStatusAsync(Guid userId, AccountStatus status, string? reason, DateTimeOffset? suspendedUntil, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PasswordChangeResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeAuditLog(FakeTransactionRunner transactions) : IAuditLog
    {
        public List<AuditEvent> Events { get; } = [];

        public bool AllInsideTransaction { get; private set; } = true;

        public void Record(AuditEvent auditEvent)
        {
            AllInsideTransaction &= transactions.Active;
            transactions.Stage(() => Events.Add(auditEvent));
        }
    }
}

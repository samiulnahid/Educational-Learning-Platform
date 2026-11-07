using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.PasswordReset;
using LearningPlatform.Application.Identity.PasswordReset.RequestPasswordReset;
using LearningPlatform.Application.Identity.PasswordReset.ResetPassword;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;
using LearningPlatform.UnitTests.TestSupport;

namespace LearningPlatform.UnitTests.Application.Identity;

/// <summary>S1.4d: forgot-password and reset-password handlers with in-memory fakes (commit/rollback honored).</summary>
public sealed class PasswordResetHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.Parse("4f1c2a7e-0d55-4c8b-9e61-0a2b3c4d5e6f");
    private const string Address = "ada@example.com";
    private const string Token = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    private const string NewPassword = "a-brand-new-password";

    // ---- Forgot password -------------------------------------------------------------------------------

    [Fact]
    public async Task Forgot_WithoutEmailDelivery_IsUnavailable_BeforeAnyAccountIsRead()
    {
        var f = new Fixture(Eligible()) { CanDeliver = false };

        var result = await f.Forgot().HandleAsync(Address);

        Assert.Equal((AuthErrorCodes.EmailUnavailable, ErrorType.Unavailable), (result.Error!.Code, result.Error.Type));
        Assert.Equal(0, f.Transactions.Runs);
        Assert.Empty(f.Accounts.Lookups);
    }

    [Fact]
    public async Task Forgot_EligibleAccount_IssuesAToken_AuditsIt_AndSendsTheEmailAfterTheCommit()
    {
        var f = new Fixture(Eligible());

        var result = await f.Forgot().HandleAsync("  " + Address + " ");

        Assert.Equal(new PasswordResetRequestOutcome(UserId, null), result.Value);
        Assert.Equal(Address, Assert.Single(f.Accounts.Lookups)); // trimmed
        var issued = Assert.Single(f.Tokens.Issued);
        Assert.Equal((UserId, AccountTokenPurpose.PasswordReset), (issued.UserId, issued.Purpose));
        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal((AuthAuditEvents.PasswordResetRequested, AuditOutcome.Success, UserId.ToString()), (audit.Action, audit.Outcome, audit.EntityId));
        Assert.Equal(1, audit.Metadata!["superseded"]);

        var sent = Assert.Single(f.Emails.Sent);
        Assert.Equal((Address, "Ada", "en", issued.Token.Value, issued.Token.ExpiresAt), (sent.Recipient.Email, sent.Recipient.FullName, sent.Recipient.LanguageCode, sent.Token, sent.ExpiresAt));
        Assert.False(sent.InsideTransaction);
        Assert.True(sent.TokenWasCommitted);
        Assert.True(sent.AuditWasCommitted);
        Assert.True(f.Transactions.AllInside);
    }

    [Fact]
    public async Task Forgot_UnknownAddress_SameResult_NoTokenNoEmail_AuditsTheMaskedAddress()
    {
        var f = new Fixture(account: null);

        var result = await f.Forgot().HandleAsync(Address);

        Assert.True(result.IsSuccess);
        Assert.Equal(new PasswordResetRequestOutcome(null, null), result.Value);
        Assert.Empty(f.Tokens.Issued);
        Assert.Empty(f.Emails.Sent);
        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal((AuthAuditEvents.PasswordResetRequested, AuditOutcome.Failure, null), (audit.Action, audit.Outcome, audit.EntityId));
        Assert.Equal(PasswordResetEligibility.UnknownAccount, audit.Metadata!["reason"]);
        Assert.Equal("a***@example.com", audit.Metadata["email"]);
        Assert.Equal(1, f.Transactions.Commits);
    }

    public static TheoryData<string, PasswordResetAccount> IneligibleAccounts => new()
    {
        { PasswordResetEligibility.AccountInactive, Eligible() with { Status = AccountStatus.Blocked } },
        { PasswordResetEligibility.AccountInactive, Eligible() with { Status = AccountStatus.Disabled } },
        { PasswordResetEligibility.AccountInactive, Eligible() with { Status = AccountStatus.Suspended, SuspendedUntil = null } },
        { PasswordResetEligibility.AccountInactive, Eligible() with { Status = AccountStatus.Suspended, SuspendedUntil = Now.AddMinutes(1) } },
        { PasswordResetEligibility.EmailNotConfirmed, Eligible() with { EmailConfirmed = false } },
        { PasswordResetEligibility.NoPassword, Eligible() with { HasPassword = false } },
    };

    [Theory]
    [MemberData(nameof(IneligibleAccounts))]
    public async Task Forgot_IneligibleAccount_SameResult_NoTokenNoEmail(string reason, PasswordResetAccount account)
    {
        var f = new Fixture(account);

        var result = await f.Forgot().HandleAsync(Address);

        Assert.Equal(new PasswordResetRequestOutcome(null, null), result.Value);
        Assert.Empty(f.Tokens.Issued);
        Assert.Empty(f.Emails.Sent);
        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal((AuditOutcome.Failure, UserId.ToString(), reason), (audit.Outcome, audit.EntityId, audit.Metadata!["reason"]));
        Assert.False(audit.Metadata.ContainsKey("email"));
    }

    [Fact]
    public async Task Forgot_SuspensionThatHasEnded_IsEligible()
    {
        var f = new Fixture(Eligible() with { Status = AccountStatus.Suspended, SuspendedUntil = Now.AddMinutes(-1) });

        await f.Forgot().HandleAsync(Address);

        Assert.Single(f.Emails.Sent);
    }

    [Fact]
    public async Task Forgot_NoPreferredLanguage_LeavesTheChoiceToTheEmails()
    {
        var f = new Fixture(Eligible() with { PreferredLanguageCode = null });

        await f.Forgot().HandleAsync(Address);

        Assert.Null(Assert.Single(f.Emails.Sent).Recipient.LanguageCode); // IAccountEmails falls back to the platform default
    }

    [Fact]
    public async Task Forgot_EmailDeliveryFails_KeepsTheCommittedToken_AndReportsOnlyTheExceptionType()
    {
        var f = new Fixture(Eligible());
        f.Emails.Failure = new InvalidOperationException("provider said: ada@example.com " + Token);

        var result = await f.Forgot().HandleAsync(Address);

        Assert.True(result.IsSuccess);
        Assert.Equal(new PasswordResetRequestOutcome(UserId, nameof(InvalidOperationException)), result.Value);
        Assert.Single(f.Tokens.Issued);
        Assert.Single(f.Audit.Events);
        Assert.Equal((1, 0), (f.Transactions.Commits, f.Transactions.Rollbacks));
    }

    [Fact]
    public async Task Forgot_FailureInsideTheTransaction_SendsNothing()
    {
        var f = new Fixture(Eligible());
        f.Tokens.IssueFailure = new TimeoutException();

        await Assert.ThrowsAsync<TimeoutException>(() => f.Forgot().HandleAsync(Address));

        Assert.Empty(f.Emails.Sent);
        Assert.Empty(f.Audit.Events);
        Assert.Equal(1, f.Transactions.Rollbacks);
    }

    // ---- Reset password --------------------------------------------------------------------------------

    [Fact]
    public async Task Reset_ValidToken_ChangesThePassword_RevokesEverySession_AuditsAndCommits()
    {
        var f = new Fixture(Eligible()) { ConsumedUser = UserId };

        var result = await f.Reset().HandleAsync(Token, NewPassword);

        Assert.True(result.IsSuccess);
        Assert.Equal((Token, AccountTokenPurpose.PasswordReset), Assert.Single(f.Tokens.Consumed));
        Assert.Equal((UserId, NewPassword), Assert.Single(f.Accounts.PasswordResets));
        Assert.Equal((UserId, SessionRevocationReasons.PasswordReset), Assert.Single(f.Sessions.RevokedAll));
        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal((AuthAuditEvents.PasswordResetCompleted, AuditOutcome.Success, UserId, UserId.ToString()), (audit.Action, audit.Outcome, audit.ActorUserId, audit.EntityId));
        Assert.Equal(2, audit.Metadata!["revokedSessions"]);
        Assert.DoesNotContain(NewPassword, AuditRedactor.ToJson(audit.Metadata) + audit, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, AuditRedactor.ToJson(audit.Metadata) + audit, StringComparison.Ordinal);
        Assert.Equal((1, 1, 0), (f.Transactions.Runs, f.Transactions.Commits, f.Transactions.Rollbacks));
        Assert.True(f.Transactions.AllInside);
    }

    [Fact]
    public async Task Reset_UnusableToken_IsTokenInvalid_AndChangesNothing()
    {
        var f = new Fixture(Eligible()) { ConsumedUser = null };

        var result = await f.Reset().HandleAsync(Token, NewPassword);

        Assert.Equal((AuthErrorCodes.TokenInvalid, ErrorType.Validation), (result.Error!.Code, result.Error.Type));
        Assert.Empty(f.Accounts.PasswordResets);
        Assert.Empty(f.Sessions.RevokedAll);
        Assert.Empty(f.Audit.Events); // no failed-reset event without a usable token
        Assert.Equal(0, f.Transactions.Commits);
    }

    [Fact]
    public async Task Reset_PasswordRejectedByPolicy_RollsBackTheTokenConsumption()
    {
        var f = new Fixture(Eligible()) { ConsumedUser = UserId };
        f.Accounts.ResetResult = Error.Validation(IdentityErrorCodes.PasswordRejected, "too short");

        var result = await f.Reset().HandleAsync(Token, "short");

        Assert.Equal((ErrorCodes.ValidationFailed, ErrorType.Validation), (result.Error!.Code, result.Error.Type));
        Assert.Empty(f.Tokens.Consumed); // the staged consumption was discarded
        Assert.Empty(f.Accounts.PasswordResets);
        Assert.Empty(f.Sessions.RevokedAll);
        Assert.Empty(f.Audit.Events); // no failed-reset event: the user can retry
        Assert.Equal((0, 1), (f.Transactions.Commits, f.Transactions.Rollbacks));
    }

    [Theory]
    [MemberData(nameof(IneligibleAccounts))]
    public async Task Reset_AccountNoLongerEligible_CommitsTheConsumption_AuditsTheFailure_AndChangesNothingElse(string reason, PasswordResetAccount account)
    {
        var f = new Fixture(account) { ConsumedUser = UserId };

        var result = await f.Reset().HandleAsync(Token, NewPassword);

        AssertConsumedForGood(f, result, reason);
    }

    [Fact]
    public async Task Reset_DeletedAccount_CommitsTheConsumption_AsUnknownAccount()
    {
        var f = new Fixture(account: null) { ConsumedUser = UserId };

        var result = await f.Reset().HandleAsync(Token, NewPassword);

        AssertConsumedForGood(f, result, PasswordResetEligibility.UnknownAccount);
    }

    [Fact]
    public async Task Reset_IneligibleAndUnusableToken_GiveTheSameError()
    {
        var ineligible = await new Fixture(Eligible() with { Status = AccountStatus.Blocked }) { ConsumedUser = UserId }.Reset().HandleAsync(Token, NewPassword);
        var unusable = await new Fixture(Eligible()) { ConsumedUser = null }.Reset().HandleAsync(Token, NewPassword);

        Assert.Same(ResetPasswordHandler.TokenInvalid, ineligible.Error);
        Assert.Same(ResetPasswordHandler.TokenInvalid, unusable.Error);
    }

    /// <summary>The token's consumption is committed with one failed-reset audit event; nothing else changes.</summary>
    private static void AssertConsumedForGood(Fixture f, Result result, string reason)
    {
        Assert.Same(ResetPasswordHandler.TokenInvalid, result.Error);
        Assert.Equal((Token, AccountTokenPurpose.PasswordReset), Assert.Single(f.Tokens.Consumed));
        Assert.Empty(f.Accounts.PasswordResets);
        Assert.Empty(f.Sessions.RevokedAll);
        Assert.Equal((1, 1, 0), (f.Transactions.Runs, f.Transactions.Commits, f.Transactions.Rollbacks));

        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal(
            (AuthAuditEvents.PasswordResetFailed, AuditOutcome.Failure, "user", UserId.ToString(), (Guid?)null),
            (audit.Action, audit.Outcome, audit.EntityType, audit.EntityId, audit.ActorUserId));
        Assert.Equal(reason, Assert.Single(audit.Metadata!).Value);
        Assert.Equal("reason", audit.Metadata!.Keys.Single());
        var stored = AuditRedactor.ToJson(audit.Metadata) + audit;
        Assert.DoesNotContain(Token, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(NewPassword, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(Address, stored, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", NewPassword)]
    [InlineData(Token, "")]
    public async Task Reset_MissingInput_IsTokenInvalid_WithoutATransaction(string token, string password)
    {
        var f = new Fixture(Eligible()) { ConsumedUser = UserId };

        Assert.Equal(AuthErrorCodes.TokenInvalid, (await f.Reset().HandleAsync(token, password)).Error!.Code);
        Assert.Equal(0, f.Transactions.Runs);
    }

    [Fact]
    public void TokenInvalid_IsOneGenericError()
    {
        Assert.Equal("The link is invalid or has expired. Request a new one.", ResetPasswordHandler.TokenInvalid.Message);
    }

    private static PasswordResetAccount Eligible() =>
        new(UserId, Address, "Ada", "en", AccountStatus.Active, null, EmailConfirmed: true, HasPassword: true);

    private sealed class Fixture(PasswordResetAccount? account)
    {
        public FakeTransactionRunner Transactions { get; } = new();

        public bool CanDeliver { get; init; } = true;

        public Guid? ConsumedUser { get; init; }

        public FakeAccounts Accounts => _accounts ??= new FakeAccounts(account, Transactions);

        public FakeTokens Tokens => _tokens ??= new FakeTokens(Transactions, () => ConsumedUser);

        public FakeSessions Sessions => _sessions ??= new FakeSessions(Transactions);

        public FakeAudit Audit => _audit ??= new FakeAudit(Transactions);

        public FakeEmails Emails => _emails ??= new FakeEmails(Transactions, Tokens, Audit);

        private FakeAccounts? _accounts;
        private FakeTokens? _tokens;
        private FakeSessions? _sessions;
        private FakeAudit? _audit;
        private FakeEmails? _emails;

        public RequestPasswordResetHandler Forgot() =>
            new(Transactions, Accounts, Tokens, Emails, new FakeSender(CanDeliver), Audit, new FixedTime());

        public ResetPasswordHandler Reset() =>
            new(Transactions, Tokens, Accounts, Sessions, Audit, new FixedTime());
    }

    private sealed class FakeAccounts(PasswordResetAccount? account, FakeTransactionRunner transactions) : IUserAccountService
    {
        public List<string> Lookups { get; } = [];

        public List<(Guid, string)> PasswordResets { get; } = [];

        public Result ResetResult { get; set; } = Result.Success();

        public Task<PasswordResetAccount?> LockForPasswordResetAsync(string email, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            Lookups.Add(email);
            return Task.FromResult(account);
        }

        public Task<PasswordResetAccount?> LockForPasswordResetAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            return Task.FromResult(account?.Id == userId ? account : null);
        }

        public Task<Result> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken = default)
        {
            if (ResetResult.IsSuccess)
            {
                transactions.Stage(() => PasswordResets.Add((userId, newPassword)));
            }

            return Task.FromResult(ResetResult);
        }

        public Task<bool> LockAndCheckSuperAdminExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<Guid>> CreateWithPasswordAsync(NewUserAccount account, string password, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> SetPreferredLanguageAsync(Guid userId, string? languageCode, CancellationToken cancellationToken = default) =>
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

    private sealed class FakeTokens(FakeTransactionRunner transactions, Func<Guid?> consumedUser) : IAccountTokenStore
    {
        public List<(Guid UserId, AccountTokenPurpose Purpose, IssuedAccountToken Token)> Issued { get; } = [];

        public List<(string, AccountTokenPurpose)> Consumed { get; } = [];

        public Exception? IssueFailure { get; set; }

        public Task<IssuedAccountToken> IssueAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken = default)
        {
            if (IssueFailure is not null)
            {
                throw IssueFailure;
            }

            var token = new IssuedAccountToken("issued-" + Guid.NewGuid().ToString("N"), Now.AddMinutes(60), SupersededCount: 1);
            transactions.Stage(() => Issued.Add((userId, purpose, token)));
            return Task.FromResult(token);
        }

        public Task<Guid?> ConsumeAsync(string? token, AccountTokenPurpose purpose, CancellationToken cancellationToken = default)
        {
            var user = consumedUser();
            if (user is not null)
            {
                transactions.Stage(() => Consumed.Add((token!, purpose)));
            }
            else
            {
                transactions.Touch();
            }

            return Task.FromResult(user);
        }

        public Task<int> SupersedeAllAsync(Guid userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> SupersedeAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeSessions(FakeTransactionRunner transactions) : ISessionStore
    {
        public List<(Guid, string)> RevokedAll { get; } = [];

        public Task<int> RevokeAllForUserAsync(Guid userId, string reason, CancellationToken cancellationToken = default)
        {
            transactions.Stage(() => RevokedAll.Add((userId, reason)));
            return Task.FromResult(2);
        }

        public Task<Guid> CreateAsync(NewSession session, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<SessionOwner>> RevokeManyAsync(IReadOnlyCollection<Guid> sessionIds, string reason, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> RevokeAsync(Guid sessionId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<string> AddRefreshTokenAsync(Guid sessionId, DateTimeOffset expiresAt, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<SessionOwner?> FindSessionByRefreshTokenAsync(string? refreshToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> RevokeOwnedAsync(Guid userId, Guid sessionId, string reason, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> RevokeOthersAsync(Guid userId, Guid keepSessionId, string reason, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> LockActiveAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeAudit(FakeTransactionRunner transactions) : IAuditLog
    {
        public List<AuditEvent> Events { get; } = [];

        public void Record(AuditEvent auditEvent) => transactions.Stage(() => Events.Add(auditEvent));
    }

    private sealed class FakeEmails(FakeTransactionRunner transactions, FakeTokens tokens, FakeAudit audit) : IAccountEmails
    {
        public List<SentEmail> Sent { get; } = [];

        public Exception? Failure { get; set; }

        public Task SendPasswordResetAsync(AccountEmailRecipient recipient, string token, DateTimeOffset expiresAt, CancellationToken cancellationToken = default)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            Sent.Add(new SentEmail(recipient, token, expiresAt, transactions.Active, tokens.Issued.Any(t => t.Token.Value == token), audit.Events.Count > 0));
            return Task.CompletedTask;
        }

        public Task SendInvitationAsync(AccountEmailRecipient recipient, string token, DateTimeOffset expiresAt, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed record SentEmail(AccountEmailRecipient Recipient, string Token, DateTimeOffset ExpiresAt, bool InsideTransaction, bool TokenWasCommitted, bool AuditWasCommitted);

    private sealed class FakeSender(bool canDeliver) : IEmailSender
    {
        public bool CanDeliver => canDeliver;

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}

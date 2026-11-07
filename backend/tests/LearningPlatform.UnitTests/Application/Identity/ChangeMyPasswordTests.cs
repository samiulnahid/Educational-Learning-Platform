using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Me.ChangePassword;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;
using LearningPlatform.UnitTests.TestSupport;

namespace LearningPlatform.UnitTests.Application.Identity;

/// <summary>
/// S1.6c: the change-password handler with commit/rollback-faithful fakes: a wrong current password commits only the
/// failure count (and a lockout event), a rejected new password and every other failure roll back, and a success
/// commits the password, reset-link supersede, revocation, replacement session and audit together.
/// </summary>
public sealed class ChangeMyPasswordTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.Parse("11111111-0000-4000-8000-000000000001");
    private static readonly Guid CurrentSession = Guid.Parse("22222222-0000-4000-8000-000000000002");
    private static readonly Guid NewSession = Guid.Parse("33333333-0000-4000-8000-000000000003");
    private const string Current = "current-password-1";
    private const string Next = "a-new-password-2";

    [Fact]
    public async Task NotSignedIn_IsSessionInvalid_WithoutATransaction()
    {
        var f = new Fixture { Caller = new Caller(null, null) };

        var result = await f.Handler().HandleAsync(new ChangePasswordRequest(Current, Next));

        Assert.Equal(AuthErrorCodes.SessionInvalid, result.Error!.Code);
        Assert.Equal(0, f.Transactions.Runs);
    }

    public static TheoryData<StatusChangeAccount?, bool> UnusableCallers => new()
    {
        { null, true },
        { Account() with { Status = AccountStatus.Blocked }, true },
        { Account() with { Status = AccountStatus.Suspended, SuspendedUntil = Now.AddDays(1) }, true },
        { Account(), false }, // the session was revoked meanwhile
    };

    [Theory]
    [MemberData(nameof(UnusableCallers))]
    public async Task AccountGoneOrInactive_OrSessionEnded_IsSessionInvalid_AndChangesNothing(StatusChangeAccount? account, bool sessionActive)
    {
        var f = new Fixture { Account = account, SessionActive = sessionActive };

        var result = await f.Handler().HandleAsync(new ChangePasswordRequest(Current, Next));

        Assert.Equal((AuthErrorCodes.SessionInvalid, ErrorType.Unauthorized), (result.Error!.Code, result.Error.Type));
        Assert.Equal(0, f.Accounts.ChangeCalls);
        f.AssertNothingCommitted();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WrongCurrentPassword_IsGeneric400_AndCommitsOnlyTheFailureCount(bool lockedOutNow)
    {
        var f = new Fixture { Outcome = new PasswordChangeResult(PasswordChangeOutcome.IncorrectPassword, lockedOutNow) };

        var result = await f.Handler().HandleAsync(new ChangePasswordRequest("wrong-password", Next));

        Assert.Same(ChangeMyPasswordHandler.PasswordIncorrect, result.Error);
        Assert.Equal((AuthErrorCodes.PasswordIncorrect, ErrorType.Validation), (result.Error!.Code, result.Error.Type));
        Assert.Equal(1, f.Transactions.Commits);
        Assert.Equal(1, f.Accounts.FailuresCommitted);
        Assert.Empty(f.Tokens.Superseded);
        Assert.Empty(f.Sessions.RevokedAll);
        Assert.Empty(f.Sessions.Created);
        Assert.Equal(lockedOutNow ? [AuthAuditEvents.LockedOut] : [], f.Audit.Events.Select(e => e.Action));
        Assert.DoesNotContain(f.Audit.Events, e => e.Action == AuthAuditEvents.PasswordChanged);
    }

    [Fact]
    public async Task RejectedNewPassword_IsValidationFailed_AndRollsBack()
    {
        var f = new Fixture { Outcome = new PasswordChangeResult(PasswordChangeOutcome.PasswordRejected) };

        var result = await f.Handler().HandleAsync(new ChangePasswordRequest(Current, "short"));

        Assert.Equal((ErrorCodes.ValidationFailed, ErrorType.Validation), (result.Error!.Code, result.Error.Type));
        f.AssertNothingCommitted();
    }

    [Fact]
    public async Task Success_SupersedesResetLinks_RevokesEverySession_CreatesTheReplacement_AuditsAndCommits()
    {
        var f = new Fixture();

        var result = await f.Handler().HandleAsync(new ChangePasswordRequest(Current, Next));

        Assert.Equal(new PasswordChanged(UserId, SystemRoles.Student, NewSession, "new-refresh-token", Now.AddDays(14)), result.Value);
        Assert.Equal((UserId, Current, Next), Assert.Single(f.Accounts.Changes));
        Assert.Equal((UserId, AccountTokenPurpose.PasswordReset), Assert.Single(f.Tokens.Superseded)); // only reset links
        Assert.Equal((UserId, SessionRevocationReasons.PasswordChanged), Assert.Single(f.Sessions.RevokedAll));
        Assert.Equal(new NewSession(UserId, Now.AddDays(14), "203.0.113.5", "Browser/1.0"), Assert.Single(f.Sessions.Created));
        Assert.Equal((NewSession, Now.AddDays(14)), Assert.Single(f.Sessions.RefreshTokens));

        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal((AuthAuditEvents.PasswordChanged, AuditOutcome.Success, "user", UserId.ToString()), (audit.Action, audit.Outcome, audit.EntityType, audit.EntityId));
        Assert.Equal((3, CurrentSession, NewSession, 2), ((int)audit.Metadata!["revokedSessions"]!, (Guid)audit.Metadata["replacedSessionId"]!, (Guid)audit.Metadata["newSessionId"]!, (int)audit.Metadata["superseded"]!));
        var stored = AuditRedactor.ToJson(audit.Metadata) + audit;
        Assert.DoesNotContain(Current, stored, StringComparison.Ordinal);
        Assert.DoesNotContain(Next, stored, StringComparison.Ordinal);
        Assert.DoesNotContain("new-refresh-token", stored, StringComparison.Ordinal);
        Assert.Equal((1, 1, 0), (f.Transactions.Runs, f.Transactions.Commits, f.Transactions.Rollbacks));
        Assert.True(f.Transactions.AllInside);
    }

    [Theory]
    [InlineData("supersede")]
    [InlineData("revoke")]
    [InlineData("create")]
    [InlineData("refresh")]
    public async Task AFailureAtAnyLaterStep_RollsBackEverything(string step)
    {
        var f = new Fixture();
        f.Tokens.FailOnSupersede = step == "supersede";
        f.Sessions.FailAt = step;

        await Assert.ThrowsAsync<TimeoutException>(() => f.Handler().HandleAsync(new ChangePasswordRequest(Current, Next)));

        f.AssertNothingCommitted();
        Assert.Equal(1, f.Transactions.Rollbacks);
    }

    [Fact]
    public void PasswordChanged_ToString_HidesTheRefreshToken()
    {
        var changed = new PasswordChanged(UserId, SystemRoles.Student, NewSession, "secret-refresh-value", Now);

        Assert.DoesNotContain("secret-refresh-value", changed.ToString(), StringComparison.Ordinal);
    }

    // ---- Fakes ------------------------------------------------------------------------------------------------

    private static StatusChangeAccount Account() => new(UserId, SystemRoles.StudentId, AccountStatus.Active, null, null);

    private sealed class Fixture
    {
        private FakeAccounts? _accounts;
        private FakeTokens? _tokens;
        private FakeSessions? _sessions;
        private FakeAudit? _audit;

        public FakeTransactionRunner Transactions { get; } = new();

        public Caller Caller { get; init; } = new(UserId, CurrentSession);

        public StatusChangeAccount? Account { get; init; } = ChangeMyPasswordTests.Account();

        public bool SessionActive { get; init; } = true;

        public PasswordChangeResult Outcome { get; init; } = new(PasswordChangeOutcome.Changed);

        public FakeAccounts Accounts => _accounts ??= new FakeAccounts(Transactions, Account, Outcome);

        public FakeTokens Tokens => _tokens ??= new FakeTokens(Transactions);

        public FakeSessions Sessions => _sessions ??= new FakeSessions(Transactions, SessionActive);

        public FakeAudit Audit => _audit ??= new FakeAudit(Transactions);

        public ChangeMyPasswordHandler Handler() => new(
            Transactions, Accounts, Tokens, Sessions, Audit, Caller, new Request(), new FixedTime(),
            new AuthenticationSettings(TimeSpan.FromDays(14), TimeSpan.FromSeconds(10)));

        public void AssertNothingCommitted()
        {
            Assert.Empty(Accounts.Changes);
            Assert.Equal(0, Accounts.FailuresCommitted);
            Assert.Empty(Tokens.Superseded);
            Assert.Empty(Sessions.RevokedAll);
            Assert.Empty(Sessions.Created);
            Assert.Empty(Audit.Events);
            Assert.Equal(0, Transactions.Commits);
        }
    }

    private sealed class FakeAccounts(FakeTransactionRunner transactions, StatusChangeAccount? account, PasswordChangeResult outcome) : IUserAccountService
    {
        public List<(Guid, string, string)> Changes { get; } = [];

        public int FailuresCommitted { get; private set; }

        public int ChangeCalls { get; private set; }

        public Task<StatusChangeAccount?> LockForStatusChangeAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            return Task.FromResult(account?.Id == userId ? account : null);
        }

        public Task<PasswordChangeResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken = default)
        {
            ChangeCalls++;
            switch (outcome.Outcome)
            {
                case PasswordChangeOutcome.Changed:
                    transactions.Stage(() => Changes.Add((userId, currentPassword, newPassword)));
                    break;
                case PasswordChangeOutcome.IncorrectPassword:
                    transactions.Stage(() => FailuresCommitted++);
                    break;
                default:
                    transactions.Touch();
                    break;
            }

            return Task.FromResult(outcome);
        }

        public Task<int> LockAndCountOtherActiveSuperAdminsAsync(Guid exceptUserId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task ChangeStatusAsync(Guid userId, AccountStatus status, string? reason, DateTimeOffset? suspendedUntil, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> LockAndCheckSuperAdminExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<Guid>> CreateWithPasswordAsync(NewUserAccount newAccount, string password, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> SetPreferredLanguageAsync(Guid userId, string? languageCode, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<PasswordResetAccount?> LockForPasswordResetAsync(string email, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<PasswordResetAccount?> LockForPasswordResetAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<Guid>> CreateInvitedAsync(NewUserAccount newAccount, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InvitationAccount?> LockForInvitationAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result> AcceptInvitationAsync(Guid userId, string password, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeTokens(FakeTransactionRunner transactions) : IAccountTokenStore
    {
        public List<(Guid, AccountTokenPurpose)> Superseded { get; } = [];

        public bool FailOnSupersede { get; set; }

        public Task<int> SupersedeAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken = default)
        {
            if (FailOnSupersede)
            {
                throw new TimeoutException();
            }

            transactions.Stage(() => Superseded.Add((userId, purpose)));
            return Task.FromResult(2);
        }

        public Task<int> SupersedeAllAsync(Guid userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("A password change supersedes reset links only.");

        public Task<IssuedAccountToken> IssueAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Guid?> ConsumeAsync(string? token, AccountTokenPurpose purpose, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeSessions(FakeTransactionRunner transactions, bool sessionActive) : ISessionStore
    {
        public List<(Guid, string)> RevokedAll { get; } = [];

        public List<NewSession> Created { get; } = [];

        public List<(Guid, DateTimeOffset)> RefreshTokens { get; } = [];

        public string? FailAt { get; set; }

        public Task<bool> LockActiveAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            return Task.FromResult(sessionActive && userId == UserId && sessionId == CurrentSession);
        }

        public Task<int> RevokeAllForUserAsync(Guid userId, string reason, CancellationToken cancellationToken = default)
        {
            Fail("revoke");
            transactions.Stage(() => RevokedAll.Add((userId, reason)));
            return Task.FromResult(3);
        }

        public Task<Guid> CreateAsync(NewSession session, CancellationToken cancellationToken = default)
        {
            Fail("create");
            transactions.Stage(() => Created.Add(session));
            return Task.FromResult(NewSession);
        }

        public Task<string> AddRefreshTokenAsync(Guid sessionId, DateTimeOffset expiresAt, CancellationToken cancellationToken = default)
        {
            Fail("refresh");
            transactions.Stage(() => RefreshTokens.Add((sessionId, expiresAt)));
            return Task.FromResult("new-refresh-token");
        }

        public Task<IReadOnlyList<SessionOwner>> RevokeManyAsync(IReadOnlyCollection<Guid> sessionIds, string reason, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> RevokeAsync(Guid sessionId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> RevokeOwnedAsync(Guid userId, Guid sessionId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<int> RevokeOthersAsync(Guid userId, Guid keepSessionId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<SessionOwner?> FindSessionByRefreshTokenAsync(string? refreshToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        private void Fail(string step)
        {
            if (FailAt == step)
            {
                throw new TimeoutException();
            }
        }
    }

    private sealed class FakeAudit(FakeTransactionRunner transactions) : IAuditLog
    {
        public List<AuditEvent> Events { get; } = [];

        public void Record(AuditEvent auditEvent) => transactions.Stage(() => Events.Add(auditEvent));
    }

    private sealed class Caller(Guid? userId, Guid? sessionId) : ICurrentUser
    {
        public Guid? UserId => userId;

        public Guid? SessionId => sessionId;

        public string? Role => userId is null ? null : SystemRoles.Student;

        public bool IsAuthenticated => userId is not null;
    }

    private sealed class Request : IRequestContext
    {
        public string? IpAddress => "203.0.113.5";

        public string? UserAgent => "Browser/1.0";

        public string? CorrelationId => null;

        public string? TraceId => null;
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}

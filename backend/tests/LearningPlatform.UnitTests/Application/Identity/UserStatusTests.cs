using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Users;
using LearningPlatform.Application.Identity.Users.ChangeStatus;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;
using LearningPlatform.UnitTests.TestSupport;

namespace LearningPlatform.UnitTests.Application.Identity;

/// <summary>S1.5b: status rules, the request validator, the policy and the status-change handler (commit/rollback honored).</summary>
public sealed class UserStatusTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid CallerId = Guid.Parse("5a5a5a5a-0000-4000-8000-000000000001");
    private static readonly Guid TargetId = Guid.Parse("7b7b7b7b-0000-4000-8000-000000000002");

    // ---- Rules ------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(AccountStatus.Active, false)]
    [InlineData(AccountStatus.Suspended, true)]
    [InlineData(AccountStatus.Blocked, true)]
    [InlineData(AccountStatus.Disabled, true)]
    public void Rules_ReasonIsRequired_ForEveryNonActiveStatus(AccountStatus status, bool required)
    {
        Assert.Equal(required, AccountStatusRules.RequiresReason(status));
        Assert.Equal(!required, AccountStatusRules.IsValidReason(status, null));
        Assert.True(AccountStatusRules.IsValidReason(status, "Policy violation"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("line\nbreak")]
    [InlineData("bell\u0007")]
    public void Rules_BlankOrControlCharacterReasons_AreInvalid(string reason)
    {
        Assert.False(AccountStatusRules.IsValidReason(AccountStatus.Blocked, reason));
    }

    [Fact]
    public void Rules_ReasonLength_IsAtMost500()
    {
        Assert.True(AccountStatusRules.IsValidReason(AccountStatus.Disabled, new string('r', 500)));
        Assert.False(AccountStatusRules.IsValidReason(AccountStatus.Disabled, new string('r', 501)));
        Assert.True(AccountStatusRules.IsValidReason(AccountStatus.Disabled, "  " + new string('r', 500) + "  ")); // trimmed
    }

    [Fact]
    public void Rules_AnEnd_IsOnlyForAFutureSuspension()
    {
        Assert.True(AccountStatusRules.IsValidEnd(AccountStatus.Suspended, Now.AddSeconds(1), Now));
        Assert.True(AccountStatusRules.IsValidEnd(AccountStatus.Suspended, null, Now));
        Assert.False(AccountStatusRules.IsValidEnd(AccountStatus.Suspended, Now, Now));
        Assert.False(AccountStatusRules.IsValidEnd(AccountStatus.Suspended, Now.AddDays(-1), Now));
        Assert.All(
            new[] { AccountStatus.Active, AccountStatus.Blocked, AccountStatus.Disabled },
            status => Assert.False(AccountStatusRules.IsValidEnd(status, Now.AddDays(1), Now)));
    }

    // ---- Validator --------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Active", null, null, true)]
    [InlineData("Active", "ignored", null, true)]
    [InlineData("Suspended", "Investigation", null, true)]
    [InlineData("Suspended", "Investigation", 3600, true)]
    [InlineData("Suspended", "Investigation", -3600, false)]
    [InlineData("Suspended", "Investigation", 0, false)]
    [InlineData("Suspended", null, null, false)]
    [InlineData("Blocked", "Abuse", null, true)]
    [InlineData("Blocked", "Abuse", 3600, false)]
    [InlineData("Disabled", "", null, false)]
    [InlineData("Disabled", "Left the school", null, true)]
    [InlineData("Active", null, 3600, false)]
    [InlineData("active", null, null, false)]
    [InlineData("Deleted", "x", null, false)]
    [InlineData("1", "x", null, false)]
    [InlineData("", null, null, false)]
    public void Validator_AcceptsOnlyConsistentRequests(string status, string? reason, int? endInSeconds, bool valid)
    {
        var request = new ChangeUserStatusRequest(status, reason, endInSeconds is { } s ? Now.AddSeconds(s) : null);

        Assert.Equal(valid, new ChangeUserStatusRequestValidator(new FixedTime()).Validate(request).IsValid);
    }

    // ---- Policy -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(AccountStatus.Active, AccountStatus.Blocked, true)]
    [InlineData(AccountStatus.Blocked, AccountStatus.Active, true)]
    [InlineData(AccountStatus.Blocked, AccountStatus.Suspended, true)]
    [InlineData(AccountStatus.Blocked, AccountStatus.Blocked, true)]
    [InlineData(AccountStatus.Suspended, AccountStatus.Disabled, false)]
    [InlineData(AccountStatus.Active, AccountStatus.Suspended, false)]
    public void Policy_BlockChanges_AreRecognized(AccountStatus current, AccountStatus requested, bool isBlockChange)
    {
        Assert.Equal(isBlockChange, UserStatusPolicy.IsBlockChange(current, requested));
    }

    [Theory]
    [InlineData(SystemRoles.SuperAdmin, true)]
    [InlineData(SystemRoles.AcademicAdmin, false)]
    [InlineData(SystemRoles.Marketing, false)]
    [InlineData(SystemRoles.Student, false)]
    [InlineData(null, false)]
    public void Policy_OnlySuperAdmin_BlocksOrUnblocks(string? role, bool allowed)
    {
        Assert.Equal(allowed, UserStatusPolicy.MayBlockOrUnblock(role));
    }

    // ---- Handler: refusals (nothing changes) ------------------------------------------------------------------

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    public async Task Handle_ForAnyoneButSuperAdmin_IsNotFound_WithoutATransaction(string role)
    {
        var f = new Fixture(Target(AccountStatus.Active)) { CallerRole = role };

        var result = await f.Handler().HandleAsync(TargetId, Request("Blocked", "x"));

        Assert.Equal(IdentityErrorCodes.UserNotFound, result.Error!.Code);
        Assert.Equal(0, f.Transactions.Runs);
    }

    [Fact]
    public async Task Handle_OwnAccount_IsRefused_WithoutATransaction()
    {
        var f = new Fixture(Target(AccountStatus.Active) with { Id = CallerId });

        var result = await f.Handler().HandleAsync(CallerId, Request("Disabled", "x"));

        Assert.Equal((IdentityErrorCodes.UserSelfChangeForbidden, ErrorType.BusinessRule), (result.Error!.Code, result.Error.Type));
        Assert.Equal(0, f.Transactions.Runs);
    }

    [Fact]
    public async Task Handle_UnknownAccount_IsNotFound_AndRollsBack()
    {
        var f = new Fixture(account: null);

        var result = await f.Handler().HandleAsync(TargetId, Request("Disabled", "x"));

        Assert.Equal(IdentityErrorCodes.UserNotFound, result.Error!.Code);
        f.AssertNothingChanged();
    }

    [Theory]
    [InlineData(0, IdentityErrorCodes.UserLastSuperAdmin)]
    [InlineData(1, IdentityErrorCodes.UserSuperAdminProtected)]
    public async Task Handle_SuperAdminTarget_IsRefused_UnderTheRoleLock(int otherActiveSuperAdmins, string code)
    {
        var f = new Fixture(Target(AccountStatus.Active) with { RoleId = SystemRoles.SuperAdminId }) { OtherSuperAdmins = otherActiveSuperAdmins };

        var result = await f.Handler().HandleAsync(TargetId, Request("Suspended", "x"));

        Assert.Equal((code, ErrorType.BusinessRule), (result.Error!.Code, result.Error.Type));
        Assert.Equal(1, f.Accounts.RoleLocks);
        Assert.True(f.Transactions.AllInside);
        f.AssertNothingChanged();
    }

    // ---- Handler: changes -------------------------------------------------------------------------------------

    [Fact]
    public async Task Handle_LeavingActive_ChangesStatus_SupersedesTokens_RevokesSessions_AuditsAndCommits()
    {
        var f = new Fixture(Target(AccountStatus.Active));

        var result = await f.Handler().HandleAsync(TargetId, Request("Suspended", "  Investigation  ", Now.AddDays(3)));

        Assert.Same(f.Queries.Detail, result.Value);
        Assert.Equal((TargetId, AccountStatus.Suspended, "Investigation", (DateTimeOffset?)Now.AddDays(3)), Assert.Single(f.Accounts.Changes));
        Assert.Equal(TargetId, Assert.Single(f.Tokens.SupersededFor));
        Assert.Equal((TargetId, SessionRevocationReasons.AccountStatusChanged), Assert.Single(f.Sessions.RevokedAll));
        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal((ChangeUserStatusHandler.AuditAction, AuditOutcome.Success, "user", TargetId.ToString(), SystemRoles.SuperAdmin), (audit.Action, audit.Outcome, audit.EntityType, audit.EntityId, audit.ActorRole));
        Assert.Equal(("Active", "Suspended"), FromTo(audit, "status"));
        Assert.Equal(((string?)null, "Investigation"), FromTo(audit, "statusReason"));
        Assert.Equal((2, 3), (audit.Metadata!["revokedSessions"], audit.Metadata["superseded"]));
        Assert.Equal((1, 1, 0), (f.Transactions.Runs, f.Transactions.Commits, f.Transactions.Rollbacks));
        Assert.True(f.Transactions.AllInside);
    }

    [Fact]
    public async Task Handle_ReturningToActive_ClearsTheReasonAndEnd_AndRestoresNothing()
    {
        var f = new Fixture(Target(AccountStatus.Suspended) with { StatusReason = "Investigation", SuspendedUntil = Now.AddDays(1) });

        await f.Handler().HandleAsync(TargetId, Request("Active", "ignored", null));

        Assert.Equal((TargetId, AccountStatus.Active, (string?)null, (DateTimeOffset?)null), Assert.Single(f.Accounts.Changes));
        Assert.Empty(f.Tokens.SupersededFor);
        Assert.Empty(f.Sessions.RevokedAll);
        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal(("Suspended", "Active"), FromTo(audit, "status"));
        Assert.Equal(("Investigation", (string?)null), FromTo(audit, "statusReason"));
        Assert.Equal((0, 0), (audit.Metadata!["revokedSessions"], audit.Metadata["superseded"]));
    }

    [Fact]
    public async Task Handle_RepeatingTheSameStatus_UpdatesTheReason_IsAudited_AndRevokesAgain()
    {
        var f = new Fixture(Target(AccountStatus.Blocked) with { StatusReason = "Old reason" });

        await f.Handler().HandleAsync(TargetId, Request("Blocked", "New reason"));

        Assert.Equal((TargetId, AccountStatus.Blocked, "New reason", (DateTimeOffset?)null), Assert.Single(f.Accounts.Changes));
        Assert.Single(f.Tokens.SupersededFor);
        Assert.Single(f.Sessions.RevokedAll);
        Assert.Equal(("Blocked", "Blocked"), FromTo(Assert.Single(f.Audit.Events), "status"));
    }

    [Theory]
    [InlineData(AccountStatus.Blocked, "Active")]
    [InlineData(AccountStatus.Blocked, "Disabled")]
    [InlineData(AccountStatus.Disabled, "Blocked")]
    [InlineData(AccountStatus.Suspended, "Disabled")]
    [InlineData(AccountStatus.Disabled, "Suspended")]
    public async Task Handle_AnyTransition_IsAllowedForSuperAdmin(AccountStatus from, string to)
    {
        var f = new Fixture(Target(from));

        var result = await f.Handler().HandleAsync(TargetId, Request(to, to == "Active" ? null : "Because"));

        Assert.True(result.IsSuccess);
        Assert.Equal(Enum.Parse<AccountStatus>(to), Assert.Single(f.Accounts.Changes).Status);
    }

    [Fact]
    public async Task Handle_EndWithANonSuspendedStatus_IsDropped()
    {
        var f = new Fixture(Target(AccountStatus.Active));

        await f.Handler().HandleAsync(TargetId, Request("Disabled", "Left", Now.AddDays(5)));

        Assert.Null(Assert.Single(f.Accounts.Changes).Until);
    }

    [Fact]
    public async Task Handle_AFailureMidway_RollsBackEverything()
    {
        var f = new Fixture(Target(AccountStatus.Active));
        f.Sessions.Failure = new TimeoutException();

        await Assert.ThrowsAsync<TimeoutException>(() => f.Handler().HandleAsync(TargetId, Request("Blocked", "Abuse")));

        f.AssertNothingChanged();
        Assert.Equal(0, f.Queries.GetCalls);
    }

    // ---- Fakes ------------------------------------------------------------------------------------------------

    private static ChangeUserStatusRequest Request(string status, string? reason, DateTimeOffset? until = null) => new(status, reason, until);

    private static StatusChangeAccount Target(AccountStatus status) => new(TargetId, SystemRoles.AcademicAdminId, status, null, null);

    private static (object? From, object? To) FromTo(AuditEvent audit, string key)
    {
        var change = (IReadOnlyDictionary<string, object?>)audit.Changes![key]!;
        return (change["from"], change["to"]);
    }

    private sealed class Fixture(StatusChangeAccount? account)
    {
        public FakeTransactionRunner Transactions { get; } = new();

        public string? CallerRole { get; init; } = SystemRoles.SuperAdmin;

        public int OtherSuperAdmins { get; init; }

        public FakeAccounts Accounts => _accounts ??= new FakeAccounts(Transactions, account, () => OtherSuperAdmins);

        public FakeTokens Tokens => _tokens ??= new FakeTokens(Transactions);

        public FakeSessions Sessions => _sessions ??= new FakeSessions(Transactions);

        public FakeAudit Audit => _audit ??= new FakeAudit(Transactions);

        public FakeQueries Queries { get; } = new();

        private FakeAccounts? _accounts;
        private FakeTokens? _tokens;
        private FakeSessions? _sessions;
        private FakeAudit? _audit;

        public ChangeUserStatusHandler Handler() =>
            new(Transactions, Accounts, Tokens, Sessions, Audit, Queries, new Caller(CallerRole), new FixedTime());

        public void AssertNothingChanged()
        {
            Assert.Empty(Accounts.Changes);
            Assert.Empty(Tokens.SupersededFor);
            Assert.Empty(Sessions.RevokedAll);
            Assert.Empty(Audit.Events);
            Assert.Equal(0, Transactions.Commits);
        }
    }

    private sealed class FakeAccounts(FakeTransactionRunner transactions, StatusChangeAccount? account, Func<int> otherSuperAdmins) : IUserAccountService
    {
        public List<(Guid Id, AccountStatus Status, string? Reason, DateTimeOffset? Until)> Changes { get; } = [];

        public int RoleLocks { get; private set; }

        public Task<StatusChangeAccount?> LockForStatusChangeAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            return Task.FromResult(account?.Id == userId ? account : null);
        }

        public Task<int> LockAndCountOtherActiveSuperAdminsAsync(Guid exceptUserId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            RoleLocks++;
            return Task.FromResult(otherSuperAdmins());
        }

        public Task ChangeStatusAsync(Guid userId, AccountStatus status, string? reason, DateTimeOffset? suspendedUntil, CancellationToken cancellationToken = default)
        {
            transactions.Stage(() => Changes.Add((userId, status, reason, suspendedUntil)));
            return Task.CompletedTask;
        }

        public Task<bool> LockAndCheckSuperAdminExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<Guid>> CreateWithPasswordAsync(NewUserAccount newAccount, string password, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> SetPreferredLanguageAsync(Guid userId, string? languageCode, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<PasswordResetAccount?> LockForPasswordResetAsync(string email, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<PasswordResetAccount?> LockForPasswordResetAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<Guid>> CreateInvitedAsync(NewUserAccount newAccount, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InvitationAccount?> LockForInvitationAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result> AcceptInvitationAsync(Guid userId, string password, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<PasswordChangeResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeTokens(FakeTransactionRunner transactions) : IAccountTokenStore
    {
        public List<Guid> SupersededFor { get; } = [];

        public Task<int> SupersedeAllAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            transactions.Stage(() => SupersededFor.Add(userId));
            return Task.FromResult(3);
        }

        public Task<IssuedAccountToken> IssueAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Guid?> ConsumeAsync(string? token, AccountTokenPurpose purpose, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<int> SupersedeAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeSessions(FakeTransactionRunner transactions) : ISessionStore
    {
        public List<(Guid, string)> RevokedAll { get; } = [];

        public Exception? Failure { get; set; }

        public Task<int> RevokeAllForUserAsync(Guid userId, string reason, CancellationToken cancellationToken = default)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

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

    private sealed class FakeQueries : IUserReadQueries
    {
        public UserDetailResponse Detail { get; } = new(
            TargetId, "t@example.com", "Target", SystemRoles.AcademicAdmin, "Suspended", "x", Now, null, true, false, null, null, null, null, Now, null);

        public int GetCalls { get; private set; }

        public Task<PagedResponse<UserSummaryResponse>> ListAsync(UserListCriteria criteria, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<UserDetailResponse?> GetAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken = default)
        {
            GetCalls++;
            return Task.FromResult<UserDetailResponse?>(Detail);
        }
    }

    private sealed class Caller(string? role) : ICurrentUser
    {
        public Guid? UserId => CallerId;

        public Guid? SessionId => null;

        public string? Role => role;

        public bool IsAuthenticated => role is not null;
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}

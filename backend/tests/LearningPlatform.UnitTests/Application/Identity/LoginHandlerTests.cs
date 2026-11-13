using LearningPlatform.UnitTests.TestSupport;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Authentication.Login;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Identity.TwoFactor;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Application.Identity;

public sealed class LoginHandlerTests
{
    private const string Password = "the-secret-password-42";
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 9, 0, 0, TimeSpan.Zero);
    private static readonly SignedInUser User = new(Guid.NewGuid(), "ada@example.com", "Ada", SystemRoles.AcademicAdmin, null, []);

    [Theory]
    [InlineData(PasswordSignInFailure.InvalidPassword, "invalid_password")]
    [InlineData(PasswordSignInFailure.LockedOut, "locked_out")]
    [InlineData(PasswordSignInFailure.AccountInactive, "account_inactive")]
    [InlineData(PasswordSignInFailure.EmailNotConfirmed, "email_not_confirmed")]
    [InlineData(PasswordSignInFailure.NoPassword, "no_password")]
    public async Task KnownAccountFailure_ReturnsTheGenericError_AndAuditsByUserId(PasswordSignInFailure failure, string reason)
    {
        var fixture = new Fixture(new PasswordSignInResult(failure, User.Id, false, null));

        var result = await fixture.Handler.HandleAsync(new LoginCommand("ada@example.com", Password, null, null));

        Assert.Equal("auth.invalid_credentials", result.Error!.Code);
        var audit = Assert.Single(fixture.Audit.Events);
        Assert.Equal((AuthAuditEvents.SignInFailed, AuditOutcome.Failure, User.Id.ToString()), (audit.Action, audit.Outcome, audit.EntityId));
        Assert.Equal(reason, audit.Metadata!["reason"]);
        Assert.False(audit.Metadata.ContainsKey("email"));
        Assert.Empty(fixture.Sessions.Created);
        AssertNoSecrets(fixture);
    }

    [Fact]
    public async Task UnknownAccount_IsAuditedWithAMaskedEmailOnly()
    {
        var fixture = new Fixture(new PasswordSignInResult(PasswordSignInFailure.UnknownAccount, null, false, null));

        var result = await fixture.Handler.HandleAsync(new LoginCommand("nobody@example.com", Password, null, null));

        Assert.Equal("auth.invalid_credentials", result.Error!.Code);
        var audit = Assert.Single(fixture.Audit.Events);
        Assert.Null(audit.EntityId);
        Assert.Equal("unknown_account", audit.Metadata!["reason"]);
        Assert.Equal("n***@example.com", audit.Metadata["email"]);
        Assert.DoesNotContain("nobody@", AuditRedactor.ToJson(audit.Metadata), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FailureThatLocksTheAccount_AlsoRecordsALockoutEvent()
    {
        var fixture = new Fixture(new PasswordSignInResult(PasswordSignInFailure.InvalidPassword, User.Id, LockedOutNow: true, null));

        await fixture.Handler.HandleAsync(new LoginCommand("ada@example.com", Password, null, null));

        Assert.Equal([AuthAuditEvents.SignInFailed, AuthAuditEvents.LockedOut], fixture.Audit.Events.Select(e => e.Action));
        Assert.Equal(User.Id.ToString(), fixture.Audit.Events[1].EntityId);
    }

    [Fact]
    public async Task Success_RevokesPresentedSessions_ThenCreatesSessionAndRefreshToken_AndAudits()
    {
        var presentedById = Guid.NewGuid();
        var presentedByRefresh = Guid.NewGuid();
        var fixture = new Fixture(new PasswordSignInResult(PasswordSignInFailure.None, User.Id, false, User));
        fixture.Sessions.SessionForRefreshToken = presentedByRefresh;

        var result = await fixture.Handler.HandleAsync(new LoginCommand(" ada@example.com ", Password, presentedById, "presented-refresh"));

        Assert.Null(result.Value.Challenge);
        var signedIn = result.Value.Session!;
        Assert.Equal(User, signedIn.User);
        // One call with both sessions (S1.8): the store locks them in the database's id order.
        Assert.Equal(["revoke", "create", "refresh"], fixture.Sessions.Calls);
        Assert.Equal(new[] { presentedById, presentedByRefresh }.Order(), Assert.Single(fixture.Sessions.RevokeBatches).Order());
        Assert.Equal(new[] { presentedById, presentedByRefresh }.Order(), fixture.Sessions.Revoked.Order());
        Assert.Equal(Now.AddDays(14), signedIn.RefreshTokenExpiresAt);
        Assert.Equal(new NewSession(User.Id, Now.AddDays(14), "203.0.113.5", "Browser/1.0"), Assert.Single(fixture.Sessions.Created));
        Assert.Equal("ada@example.com", fixture.SignIn.Email); // trimmed
        var audit = Assert.Single(fixture.Audit.Events);
        Assert.Equal((AuthAuditEvents.SignedIn, AuditOutcome.Success, User.Id, SystemRoles.AcademicAdmin), (audit.Action, audit.Outcome, audit.ActorUserId, audit.ActorRole));
        Assert.Equal(signedIn.SessionId, audit.Metadata!["sessionId"]);
        Assert.Equal(2, audit.Metadata["replacedSessions"]);
        // The ids of the sessions this sign-in ended (S1.8), never tokens.
        Assert.Equal(
            new[] { presentedById, presentedByRefresh }.Order(),
            Assert.IsType<Guid[]>(audit.Metadata["replacedSessionIds"]).Order());
        Assert.True(fixture.Transactions.AllInside);
        AssertNoSecrets(fixture);
        Assert.DoesNotContain(signedIn.RefreshToken, signedIn.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, TwoFactorChallengePurpose.Setup, "setup")]
    [InlineData(true, TwoFactorChallengePurpose.Verify, "verify")]
    public async Task SuperAdmin_CorrectPassword_CreatesNoSession_ButAFiveMinuteChallenge(bool enabled, TwoFactorChallengePurpose purpose, string step)
    {
        var superAdmin = User with { Role = SystemRoles.SuperAdmin, Permissions = Permissions.All };
        var fixture = new Fixture(new PasswordSignInResult(PasswordSignInFailure.None, superAdmin.Id, false, superAdmin));
        fixture.TwoFactorAccounts.Enabled = enabled;
        fixture.Sessions.SessionForRefreshToken = Guid.NewGuid();

        var result = await fixture.Handler.HandleAsync(new LoginCommand("root@example.com", Password, Guid.NewGuid(), "presented-refresh"));

        Assert.Null(result.Value.Session);
        Assert.Equal(purpose, result.Value.Challenge!.Purpose);
        Assert.Equal((superAdmin.Id, purpose, Now.AddMinutes(5)), Assert.Single(fixture.Challenges.Issued));
        // S2.5-3: no session, no refresh token, and the browser's previous session is ended only after the second factor.
        Assert.Empty(fixture.Sessions.Calls);
        var audit = Assert.Single(fixture.Audit.Events);
        Assert.Equal((TwoFactorAuditEvents.Required, AuditOutcome.Success, superAdmin.Id), (audit.Action, audit.Outcome, audit.ActorUserId));
        Assert.Equal(step, audit.Metadata!["step"]);
        Assert.DoesNotContain("challenge-value", result.Value.ToString(), StringComparison.Ordinal);
        Assert.True(fixture.Transactions.AllInside);
        AssertNoSecrets(fixture);
    }

    [Theory]
    [InlineData("", Password)]
    [InlineData("ada@example.com", "")]
    public async Task EmptyInput_FailsWithoutTouchingAnything(string email, string password)
    {
        var fixture = new Fixture(new PasswordSignInResult(PasswordSignInFailure.None, User.Id, false, User));

        var result = await fixture.Handler.HandleAsync(new LoginCommand(email, password, null, null));

        Assert.Equal("auth.invalid_credentials", result.Error!.Code);
        Assert.Equal(0, fixture.Transactions.Runs);
    }

    [Fact]
    public void Command_ToString_HidesPasswordAndRefreshToken()
    {
        var text = new LoginCommand("ada@example.com", Password, Guid.NewGuid(), "refresh-value").ToString();

        Assert.DoesNotContain(Password, text, StringComparison.Ordinal);
        Assert.DoesNotContain("refresh-value", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ada@example.com", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Permissions_SuperAdminHoldsAll_OtherRolesNoneUntilGranted()
    {
        Assert.Equal(Permissions.All, RolePermissions.Resolve(SystemRoles.SuperAdmin, []));
        Assert.All(new[] { SystemRoles.AcademicAdmin, SystemRoles.Marketing, SystemRoles.Student, "Unknown" }, role => Assert.Empty(RolePermissions.Resolve(role, [])));
        Assert.Equal(Permissions.All.Count, Permissions.All.Distinct().Count());
        Assert.All(Permissions.All, code => Assert.Matches("^[a-z]+\\.[a-z-]+$", code));
    }

    private static void AssertNoSecrets(Fixture fixture)
    {
        foreach (var auditEvent in fixture.Audit.Events)
        {
            var stored = AuditRedactor.ToJson(auditEvent.Changes) + AuditRedactor.ToJson(auditEvent.Metadata) + auditEvent;
            Assert.DoesNotContain(Password, stored, StringComparison.Ordinal);
        }
    }

    private sealed class Fixture
    {
        public Fixture(PasswordSignInResult signInResult)
        {
            Transactions = new FakeTransactionRunner();
            SignIn = new FakeSignIn(signInResult, Transactions);
            Sessions = new FakeSessions(Transactions);
            Audit = new FakeAudit(Transactions);
            TwoFactorAccounts = new FakeTwoFactorAccounts(Transactions);
            Challenges = new FakeChallenges(Transactions);
            Handler = new LoginHandler(
                Transactions, SignIn, Sessions, TwoFactorAccounts, Challenges, Audit, new FakeRequest(), new FixedTime(),
                new AuthenticationSettings(TimeSpan.FromDays(14), TimeSpan.FromSeconds(10)));
        }

        public FakeTransactionRunner Transactions { get; }

        public FakeSignIn SignIn { get; }

        public FakeSessions Sessions { get; }

        public FakeAudit Audit { get; }

        public FakeTwoFactorAccounts TwoFactorAccounts { get; }

        public FakeChallenges Challenges { get; }

        public LoginHandler Handler { get; }
    }

    /// <summary>Only <see cref="LockAsync"/> is used by sign-in; the other steps belong to the two-factor handlers.</summary>
    private sealed class FakeTwoFactorAccounts(FakeTransactionRunner transactions) : ITwoFactorAccountService
    {
        public bool Enabled { get; set; }

        public Task<TwoFactorAccount?> LockAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            return Task.FromResult<TwoFactorAccount?>(new TwoFactorAccount(
                userId, SystemRoles.SuperAdmin, "root@example.com", "Root", null, AccountStatus.Active, null, false, Enabled, Permissions.All));
        }

        public Task<Guid?> FindByEmailAsync(string email, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> RecordFailedAttemptAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task ResetFailedAttemptsAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task RecordSignInAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> CheckPasswordAsync(Guid userId, string password, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public PendingTotpSecret CreatePendingSecret(string accountName) => throw new NotSupportedException();

        public long? MatchPendingCode(string protectedPendingSecret, string code) => throw new NotSupportedException();

        public Task<TotpVerification> VerifyCodeAsync(Guid userId, string code, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task EnableAsync(Guid userId, string protectedPendingSecret, long acceptedTimeStep, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<NewRecoveryCodes> ReplaceRecoveryCodesAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<int?> ConsumeRecoveryCodeAsync(Guid userId, string code, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<int> ResetAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeChallenges(FakeTransactionRunner transactions) : ITwoFactorChallengeStore
    {
        public List<(Guid UserId, TwoFactorChallengePurpose Purpose, DateTimeOffset ExpiresAt)> Issued { get; } = [];

        public Task<IssuedTwoFactorChallenge> IssueAsync(
            Guid userId, TwoFactorChallengePurpose purpose, DateTimeOffset expiresAt, string? protectedPendingSecret, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            Issued.Add((userId, purpose, expiresAt));
            return Task.FromResult(new IssuedTwoFactorChallenge("challenge-value-not-a-real-token", purpose, expiresAt));
        }

        public Task<ConsumedTwoFactorChallenge?> ConsumeAsync(string? value, TwoFactorChallengePurpose purpose, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> SupersedeAllAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeSignIn(PasswordSignInResult result, FakeTransactionRunner transactions) : IPasswordSignInService
    {
        public string? Email { get; private set; }

        public Task<PasswordSignInResult> CheckPasswordAsync(string email, string password, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            Email = email;
            return Task.FromResult(result);
        }
    }

    private sealed class FakeSessions(FakeTransactionRunner transactions) : ISessionStore
    {
        public List<string> Calls { get; } = [];

        public List<Guid> Revoked { get; } = [];

        public List<NewSession> Created { get; } = [];

        public Guid? SessionForRefreshToken { get; set; }

        public Task<Guid> CreateAsync(NewSession session, CancellationToken cancellationToken = default)
        {
            Track("create");
            transactions.Stage(() => Created.Add(session));
            return Task.FromResult(Guid.NewGuid());
        }

        /// <summary>The batches the handler handed to the store (one call, so the store can lock them in id order).</summary>
        public List<Guid[]> RevokeBatches { get; } = [];

        public Task<IReadOnlyList<SessionOwner>> RevokeManyAsync(IReadOnlyCollection<Guid> sessionIds, string reason, CancellationToken cancellationToken = default)
        {
            Track("revoke");
            Assert.Equal(LoginHandler.ReplacedReason, reason);
            var batch = sessionIds.ToArray();
            RevokeBatches.Add(batch);
            transactions.Stage(() => Revoked.AddRange(batch));
            return Task.FromResult<IReadOnlyList<SessionOwner>>(batch.Select(id => new SessionOwner(id, User.Id)).ToList());
        }

        public Task<bool> RevokeAsync(Guid sessionId, string reason, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Sign-in revokes through RevokeManyAsync (S1.8: database lock order).");

        public Task<string> AddRefreshTokenAsync(Guid sessionId, DateTimeOffset expiresAt, CancellationToken cancellationToken = default)
        {
            Track("refresh");
            return Task.FromResult("refresh-token-value");
        }

        public Task<SessionOwner?> FindSessionByRefreshTokenAsync(string? refreshToken, CancellationToken cancellationToken = default) =>
            Task.FromResult(refreshToken is null || SessionForRefreshToken is null ? null : new SessionOwner(SessionForRefreshToken.Value, User.Id));

        public Task<int> RevokeAllForUserAsync(Guid userId, string reason, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        private void Track(string call)
        {
            transactions.Touch();
            Calls.Add(call);
        }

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

        public void Record(AuditEvent auditEvent)
        {
            transactions.Stage(() => Events.Add(auditEvent));
        }
    }

    private sealed class FakeRequest : IRequestContext
    {
        public string? IpAddress => "203.0.113.5";

        public string? UserAgent => "Browser/1.0";

        public string? CorrelationId => "corr";

        public string? TraceId => "trace";
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}

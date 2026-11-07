using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Identity.Invitations;
using LearningPlatform.Application.Identity.Invitations.AcceptInvitation;
using LearningPlatform.Application.Identity.Invitations.CreateInvitation;
using LearningPlatform.Application.Identity.Invitations.ResendInvitation;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;
using LearningPlatform.UnitTests.TestSupport;

namespace LearningPlatform.UnitTests.Application.Identity;

/// <summary>S1.4e: invitation policy, eligibility and the create / resend / accept handlers (commit and rollback honored).</summary>
public sealed class InvitationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 6, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid InviteeId = Guid.Parse("7a1e7a1e-0000-4000-8000-00000000a11c");
    private const string Address = "teacher@example.com";
    private const string Token = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    private const string Password = "a-strong-first-password";

    // ---- Policy and eligibility ----------------------------------------------------------------------------

    [Theory]
    [InlineData(SystemRoles.SuperAdmin, InvitationTypes.AcademicAdmin, true)]
    [InlineData(SystemRoles.SuperAdmin, "SuperAdmin", false)]
    [InlineData(SystemRoles.SuperAdmin, "Marketing", false)]
    [InlineData(SystemRoles.SuperAdmin, "Student", false)]
    [InlineData(SystemRoles.SuperAdmin, "academicadmin", false)]
    [InlineData(SystemRoles.SuperAdmin, null, false)]
    [InlineData(SystemRoles.AcademicAdmin, InvitationTypes.AcademicAdmin, false)]
    [InlineData(SystemRoles.Marketing, InvitationTypes.AcademicAdmin, false)]
    [InlineData(SystemRoles.Student, InvitationTypes.AcademicAdmin, false)]
    [InlineData(null, InvitationTypes.AcademicAdmin, false)]
    public void Policy_OnlySuperAdmin_MayInviteAcademicAdmin(string? inviter, string? type, bool allowed)
    {
        Assert.Equal(allowed ? SystemRoles.AcademicAdminId : null, InvitationPolicy.RoleFor(inviter, type));
    }

    [Fact]
    public void Policy_NeverYieldsTheSuperAdminRole()
    {
        string?[] roles = [SystemRoles.SuperAdmin, SystemRoles.AcademicAdmin, SystemRoles.Marketing, SystemRoles.Student, null];
        string?[] types = [.. InvitationTypes.All, "SuperAdmin", SystemRoles.SuperAdminId.ToString(), "", null];
        Assert.All(roles, role => Assert.All(types, type => Assert.NotEqual(SystemRoles.SuperAdminId, InvitationPolicy.RoleFor(role, type))));
        Assert.False(InvitationPolicy.CanManage(SystemRoles.SuperAdmin, SystemRoles.SuperAdminId));
    }

    [Theory]
    [InlineData(SystemRoles.SuperAdmin, "AcademicAdmin", true)]
    [InlineData(SystemRoles.SuperAdmin, "Marketing", false)]
    [InlineData(SystemRoles.SuperAdmin, "Student", false)]
    [InlineData(SystemRoles.AcademicAdmin, "AcademicAdmin", false)]
    [InlineData(null, "AcademicAdmin", false)]
    public void Policy_CanManage_OnlyRolesTheCallerMayInvite(string? caller, string role, bool expected)
    {
        Assert.Equal(expected, InvitationPolicy.CanManage(caller, SystemRoles.All.Single(r => r.Name == role).Id));
    }

    public static TheoryData<string, InvitationAccount?> NotPending => new()
    {
        { InvitationEligibility.UnknownAccount, null },
        { InvitationEligibility.AccountInactive, Pending() with { Status = AccountStatus.Blocked } },
        { InvitationEligibility.AccountInactive, Pending() with { Status = AccountStatus.Disabled } },
        { InvitationEligibility.AccountInactive, Pending() with { Status = AccountStatus.Suspended, SuspendedUntil = Now.AddDays(1) } },
        { InvitationEligibility.AlreadyAccepted, Pending() with { HasPassword = true } },
        { InvitationEligibility.AlreadyAccepted, Pending() with { EmailConfirmed = true } },
    };

    [Theory]
    [MemberData(nameof(NotPending))]
    public void Eligibility_NotPending_HasAReason(string reason, InvitationAccount? account)
    {
        Assert.Equal(reason, InvitationEligibility.CheckPending(account, Now));
    }

    [Fact]
    public void Eligibility_Pending_IsNull()
    {
        Assert.Null(InvitationEligibility.CheckPending(Pending(), Now));
        Assert.Null(InvitationEligibility.CheckPending(Pending() with { Status = AccountStatus.Suspended, SuspendedUntil = Now.AddDays(-1) }, Now));
    }

    // ---- Create ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Create_WithoutEmailDelivery_Is503_AndCreatesNothing()
    {
        var f = new Fixture { CanDeliver = false };

        var result = await f.Create().HandleAsync(Request());

        Assert.Equal((AuthErrorCodes.EmailUnavailable, ErrorType.Unavailable), (result.Error!.Code, result.Error.Type));
        Assert.Equal(0, f.Transactions.Runs);
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    public async Task Create_ByANonSuperAdmin_IsForbidden_AndCreatesNothing(string role)
    {
        var f = new Fixture { CallerRole = role };

        var result = await f.Create().HandleAsync(Request());

        Assert.Equal((IdentityErrorCodes.InvitationTypeForbidden, ErrorType.Forbidden), (result.Error!.Code, result.Error.Type));
        Assert.Equal(0, f.Transactions.Runs);
    }

    [Fact]
    public async Task Create_CreatesTheAccountWithTheDerivedRole_IssuesA7DayToken_Audits_AndEmailsAfterTheCommit()
    {
        var f = new Fixture();

        var result = await f.Create().HandleAsync(Request(email: "  " + Address + " ", name: " Teacher One "));

        var created = Assert.Single(f.Accounts.Created);
        Assert.Equal(new NewUserAccount(Address, "Teacher One", SystemRoles.AcademicAdminId, "bn", EmailConfirmed: false), created);
        var issued = Assert.Single(f.Tokens.Issued);
        Assert.Equal((InviteeId, AccountTokenPurpose.Invitation), (issued.UserId, issued.Purpose));

        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal((InvitationAuditEvents.Created, AuditOutcome.Success, InviteeId.ToString()), (audit.Action, audit.Outcome, audit.EntityId));
        Assert.Equal(SystemRoles.AcademicAdmin, audit.Metadata!["role"]);
        Assert.False(audit.Metadata.ContainsKey("email"));

        var sent = Assert.Single(f.Emails.Sent);
        Assert.Equal((Address, "Teacher One", "bn", issued.Token.Value), (sent.Recipient.Email, sent.Recipient.FullName, sent.Recipient.LanguageCode, sent.Token));
        Assert.False(sent.InsideTransaction);
        Assert.True(sent.TokenWasCommitted);

        Assert.Equal(
            new InvitationResponse(InviteeId, Address, "Teacher One", SystemRoles.AcademicAdmin, "bn", issued.Token.ExpiresAt, EmailSent: true),
            result.Value.Invitation);
        Assert.Null(result.Value.DeliveryFailure);
        Assert.DoesNotContain(issued.Token.Value, result.Value.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_DuplicateEmail_RollsBack_NoTokenNoAuditNoEmail()
    {
        var f = new Fixture();
        f.Accounts.CreateResult = Error.Conflict(IdentityErrorCodes.EmailTaken, "taken");

        var result = await f.Create().HandleAsync(Request());

        Assert.Equal((IdentityErrorCodes.EmailTaken, ErrorType.Conflict), (result.Error!.Code, result.Error.Type));
        Assert.Empty(f.Accounts.Created);
        Assert.Empty(f.Tokens.Issued);
        Assert.Empty(f.Audit.Events);
        Assert.Empty(f.Emails.Sent);
        Assert.Equal((0, 1), (f.Transactions.Commits, f.Transactions.Rollbacks));
    }

    [Fact]
    public async Task Create_EmailDeliveryFails_KeepsTheAccountAndToken_AndReportsEmailSentFalse()
    {
        var f = new Fixture();
        f.Emails.Failure = new InvalidOperationException("provider: " + Address);

        var result = await f.Create().HandleAsync(Request());

        Assert.False(result.Value.Invitation.EmailSent);
        Assert.Equal(nameof(InvalidOperationException), result.Value.DeliveryFailure);
        Assert.Single(f.Accounts.Created);
        Assert.Single(f.Tokens.Issued);
        Assert.Equal(1, f.Transactions.Commits);
    }

    // ---- Resend -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Resend_PendingInvitation_IssuesANewToken_AuditsTheSupersededCount_AndEmailsAfterTheCommit()
    {
        var f = new Fixture { Account = Pending() };

        var result = await f.Resend().HandleAsync(InviteeId);

        var issued = Assert.Single(f.Tokens.Issued);
        Assert.Equal(AccountTokenPurpose.Invitation, issued.Purpose);
        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal((InvitationAuditEvents.Resent, 1), (audit.Action, audit.Metadata!["superseded"]));
        var sent = Assert.Single(f.Emails.Sent);
        Assert.False(sent.InsideTransaction);
        Assert.True(sent.TokenWasCommitted);
        Assert.Equal("en", sent.Recipient.LanguageCode);
        Assert.True(result.Value.Invitation.EmailSent);
        Assert.Equal(SystemRoles.AcademicAdmin, result.Value.Invitation.Role);
    }

    [Theory]
    [MemberData(nameof(NotPending))]
    public async Task Resend_NotPending_IsNotFound_AndIssuesNothing(string reason, InvitationAccount? account)
    {
        Assert.NotNull(reason);
        var f = new Fixture { Account = account };

        var result = await f.Resend().HandleAsync(InviteeId);

        Assert.Equal((IdentityErrorCodes.InvitationNotFound, ErrorType.NotFound), (result.Error!.Code, result.Error.Type));
        Assert.Empty(f.Tokens.Issued);
        Assert.Empty(f.Audit.Events);
        Assert.Empty(f.Emails.Sent);
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin, "AcademicAdmin")] // the caller may not manage it
    [InlineData(SystemRoles.SuperAdmin, "SuperAdmin")]       // never manageable
    [InlineData(SystemRoles.SuperAdmin, "Student")]          // not invitable in S1
    public async Task Resend_AnAccountTheCallerMayNotManage_IsNotFound(string caller, string accountRole)
    {
        var f = new Fixture { CallerRole = caller, Account = Pending() with { RoleId = SystemRoles.All.Single(r => r.Name == accountRole).Id } };

        var result = await f.Resend().HandleAsync(InviteeId);

        Assert.Equal(IdentityErrorCodes.InvitationNotFound, result.Error!.Code);
        Assert.Empty(f.Tokens.Issued);
    }

    [Fact]
    public async Task Resend_WithoutEmailDelivery_Is503()
    {
        var f = new Fixture { Account = Pending(), CanDeliver = false };

        Assert.Equal(AuthErrorCodes.EmailUnavailable, (await f.Resend().HandleAsync(InviteeId)).Error!.Code);
        Assert.Equal(0, f.Transactions.Runs);
    }

    // ---- Accept -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Accept_ValidToken_SetsThePassword_Audits_AndCommits()
    {
        var f = new Fixture { Account = Pending(), ConsumedUser = InviteeId };

        var result = await f.Accept().HandleAsync(Token, Password);

        Assert.True(result.IsSuccess);
        Assert.Equal((Token, AccountTokenPurpose.Invitation), Assert.Single(f.Tokens.Consumed));
        Assert.Equal((InviteeId, Password), Assert.Single(f.Accounts.Accepted));
        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal(
            (InvitationAuditEvents.Accepted, AuditOutcome.Success, (Guid?)InviteeId, SystemRoles.AcademicAdmin),
            (audit.Action, audit.Outcome, audit.ActorUserId, audit.ActorRole));
        Assert.DoesNotContain(Password, AuditRedactor.ToJson(audit.Metadata) + audit, StringComparison.Ordinal);
        Assert.Equal((1, 0), (f.Transactions.Commits, f.Transactions.Rollbacks));
    }

    [Fact]
    public async Task Accept_UnusableToken_IsTokenInvalid_WithoutAnyChangeOrAudit()
    {
        var f = new Fixture { Account = Pending(), ConsumedUser = null };

        var result = await f.Accept().HandleAsync(Token, Password);

        Assert.Same(InvitationErrors.TokenInvalid, result.Error);
        Assert.Empty(f.Accounts.Accepted);
        Assert.Empty(f.Audit.Events);
        Assert.Equal(0, f.Transactions.Commits);
    }

    [Theory]
    [MemberData(nameof(NotPending))]
    public async Task Accept_AccountThatCannotAccept_UsesUpTheToken_AndAuditsTheFailure(string reason, InvitationAccount? account)
    {
        var f = new Fixture { Account = account, ConsumedUser = InviteeId };

        var result = await f.Accept().HandleAsync(Token, Password);

        Assert.Same(InvitationErrors.TokenInvalid, result.Error);
        Assert.Single(f.Tokens.Consumed);
        Assert.Empty(f.Accounts.Accepted);
        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal((InvitationAuditEvents.AcceptFailed, AuditOutcome.Failure, InviteeId.ToString(), reason), (audit.Action, audit.Outcome, audit.EntityId, audit.Metadata!["reason"]));
        Assert.Equal((1, 0), (f.Transactions.Commits, f.Transactions.Rollbacks));
    }

    [Fact]
    public async Task Accept_PasswordRejected_RollsBackTheConsumption()
    {
        var f = new Fixture { Account = Pending(), ConsumedUser = InviteeId };
        f.Accounts.AcceptResult = Error.Validation(IdentityErrorCodes.PasswordRejected, "too short");

        var result = await f.Accept().HandleAsync(Token, "short");

        Assert.Equal((ErrorCodes.ValidationFailed, ErrorType.Validation), (result.Error!.Code, result.Error.Type));
        Assert.Empty(f.Tokens.Consumed);
        Assert.Empty(f.Accounts.Accepted);
        Assert.Empty(f.Audit.Events);
        Assert.Equal((0, 1), (f.Transactions.Commits, f.Transactions.Rollbacks));
    }

    [Theory]
    [InlineData("", Password)]
    [InlineData(Token, "")]
    public async Task Accept_MissingInput_IsTokenInvalid_WithoutATransaction(string token, string password)
    {
        var f = new Fixture { Account = Pending(), ConsumedUser = InviteeId };

        Assert.Same(InvitationErrors.TokenInvalid, (await f.Accept().HandleAsync(token, password)).Error);
        Assert.Equal(0, f.Transactions.Runs);
    }

    // ---- Fakes ------------------------------------------------------------------------------------------------

    private static CreateInvitationRequest Request(string email = Address, string name = "Teacher One") =>
        new(email, name, "bn", InvitationTypes.AcademicAdmin);

    private static InvitationAccount Pending() =>
        new(InviteeId, Address, "Teacher One", "en", SystemRoles.AcademicAdminId, AccountStatus.Active, null, EmailConfirmed: false, HasPassword: false);

    private sealed class Fixture
    {
        private FakeAccounts? _accounts;
        private FakeTokens? _tokens;
        private FakeAudit? _audit;
        private FakeEmails? _emails;

        public FakeTransactionRunner Transactions { get; } = new();

        public bool CanDeliver { get; init; } = true;

        public string? CallerRole { get; init; } = SystemRoles.SuperAdmin;

        public InvitationAccount? Account { get; init; }

        public Guid? ConsumedUser { get; init; }

        public FakeAccounts Accounts => _accounts ??= new FakeAccounts(Transactions, () => Account);

        public FakeTokens Tokens => _tokens ??= new FakeTokens(Transactions, () => ConsumedUser);

        public FakeAudit Audit => _audit ??= new FakeAudit(Transactions);

        public FakeEmails Emails => _emails ??= new FakeEmails(Transactions, Tokens);

        public CreateInvitationHandler Create() =>
            new(Transactions, Accounts, Tokens, Emails, new FakeSender(CanDeliver), Audit, new Caller(CallerRole));

        public ResendInvitationHandler Resend() =>
            new(Transactions, Accounts, Tokens, Emails, new FakeSender(CanDeliver), Audit, new Caller(CallerRole), new FixedTime());

        public AcceptInvitationHandler Accept() => new(Transactions, Tokens, Accounts, Audit, new FixedTime());
    }

    private sealed class FakeAccounts(FakeTransactionRunner transactions, Func<InvitationAccount?> account) : IUserAccountService
    {
        public List<NewUserAccount> Created { get; } = [];

        public List<(Guid, string)> Accepted { get; } = [];

        public Result<Guid> CreateResult { get; set; } = InviteeId;

        public Result AcceptResult { get; set; } = Result.Success();

        public Task<Result<Guid>> CreateInvitedAsync(NewUserAccount newAccount, CancellationToken cancellationToken = default)
        {
            if (CreateResult.IsSuccess)
            {
                transactions.Stage(() => Created.Add(newAccount));
            }
            else
            {
                transactions.Touch();
            }

            return Task.FromResult(CreateResult);
        }

        public Task<InvitationAccount?> LockForInvitationAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            var found = account();
            return Task.FromResult(found?.Id == userId ? found : null);
        }

        public Task<Result> AcceptInvitationAsync(Guid userId, string password, CancellationToken cancellationToken = default)
        {
            if (AcceptResult.IsSuccess)
            {
                transactions.Stage(() => Accepted.Add((userId, password)));
            }

            return Task.FromResult(AcceptResult);
        }

        public Task<bool> LockAndCheckSuperAdminExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<Guid>> CreateWithPasswordAsync(NewUserAccount newAccount, string password, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> SetPreferredLanguageAsync(Guid userId, string? languageCode, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<PasswordResetAccount?> LockForPasswordResetAsync(string email, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<PasswordResetAccount?> LockForPasswordResetAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken = default) => throw new NotSupportedException();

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

        public Task<IssuedAccountToken> IssueAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken = default)
        {
            var token = new IssuedAccountToken("issued-" + Guid.NewGuid().ToString("N"), Now.AddDays(7), SupersededCount: 1);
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

    private sealed class FakeAudit(FakeTransactionRunner transactions) : IAuditLog
    {
        public List<AuditEvent> Events { get; } = [];

        public void Record(AuditEvent auditEvent) => transactions.Stage(() => Events.Add(auditEvent));
    }

    private sealed class FakeEmails(FakeTransactionRunner transactions, FakeTokens tokens) : IAccountEmails
    {
        public List<SentEmail> Sent { get; } = [];

        public Exception? Failure { get; set; }

        public Task SendInvitationAsync(AccountEmailRecipient recipient, string token, DateTimeOffset expiresAt, CancellationToken cancellationToken = default)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            Sent.Add(new SentEmail(recipient, token, transactions.Active, tokens.Issued.Any(t => t.Token.Value == token)));
            return Task.CompletedTask;
        }

        public Task SendPasswordResetAsync(AccountEmailRecipient recipient, string token, DateTimeOffset expiresAt, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed record SentEmail(AccountEmailRecipient Recipient, string Token, bool InsideTransaction, bool TokenWasCommitted);

    private sealed class FakeSender(bool canDeliver) : IEmailSender
    {
        public bool CanDeliver => canDeliver;

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class Caller(string? role) : ICurrentUser
    {
        public Guid? UserId => role is null ? null : Guid.Parse("5a5a5a5a-0000-4000-8000-000000000001");

        public Guid? SessionId => null;

        public string? Role => role;

        public bool IsAuthenticated => role is not null;
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}

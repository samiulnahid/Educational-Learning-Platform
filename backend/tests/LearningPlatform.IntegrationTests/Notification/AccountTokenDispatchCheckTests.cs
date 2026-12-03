using System.Buffers.Text;
using System.Security.Cryptography;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Notification;

/// <summary>
/// G1 S2: Identity's read-only dispatch check against a disposable database. A token email may be sent only while the
/// token is current (exact owner and purpose, unconsumed, not superseded, unexpired) and the account still qualifies
/// under the rules that issued it; the answer is the recipient read now. Nothing is consumed or locked.
/// </summary>
public sealed class AccountTokenDispatchCheckTests(NotificationApiFactory factory) : IClassFixture<NotificationApiFactory>, IDisposable
{
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    public void Dispose() => factory.Clock.Reset();

    [Fact]
    public async Task ACurrentResetToken_ForAnEligibleAccount_GivesTheRecipientReadNow()
    {
        var account = await TestAccounts.CreateAsync(factory, preferredLanguage: "bn");
        var token = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);

        var recipient = await CheckAsync(account.Id, AccountTokenPurpose.PasswordReset, token);

        Assert.NotNull(recipient);
        Assert.Equal((account.Email, "Login Test", "bn"), (recipient.Email, recipient.FullName, recipient.LanguageCode));
    }

    [Fact]
    public async Task APendingInvitation_GivesTheRecipient()
    {
        var invited = await TestAccounts.CreateAsync(factory, password: null, emailConfirmed: false);
        var token = await IssueAsync(invited.Id, AccountTokenPurpose.Invitation);

        var recipient = await CheckAsync(invited.Id, AccountTokenPurpose.Invitation, token);

        Assert.Equal(invited.Email, recipient?.Email);
    }

    [Fact]
    public async Task TheCheck_IsReadOnly_TheTokenStaysUsable_AndNoTransactionIsNeeded()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var token = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);

        Assert.NotNull(await CheckAsync(account.Id, AccountTokenPurpose.PasswordReset, token));
        Assert.NotNull(await CheckAsync(account.Id, AccountTokenPurpose.PasswordReset, token));

        Assert.Equal("<null>", _db.Single(
            $"SELECT coalesce(consumed_at::text, '<null>') FROM identity.account_tokens WHERE user_id = '{account.Id}'"));
        Assert.Equal(account.Id, await ConsumeAsync(token, AccountTokenPurpose.PasswordReset));
    }

    [Fact]
    public async Task ASupersededToken_IsNotDeliverable_ButTheNewOneIs()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var first = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);
        var second = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);

        Assert.Null(await CheckAsync(account.Id, AccountTokenPurpose.PasswordReset, first));
        Assert.NotNull(await CheckAsync(account.Id, AccountTokenPurpose.PasswordReset, second));
    }

    [Fact]
    public async Task AConsumedToken_IsNotDeliverable()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var token = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);
        Assert.Equal(account.Id, await ConsumeAsync(token, AccountTokenPurpose.PasswordReset));

        Assert.Null(await CheckAsync(account.Id, AccountTokenPurpose.PasswordReset, token));
    }

    [Fact]
    public async Task AnExpiredToken_IsNotDeliverable()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var token = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);

        factory.Clock.Advance(TimeSpan.FromMinutes(61)); // reset tokens live 60 minutes

        Assert.Null(await CheckAsync(account.Id, AccountTokenPurpose.PasswordReset, token));
    }

    [Fact]
    public async Task AnotherPurpose_AnotherUser_AMalformedToken_OrAnUnsupportedPurpose_IsNotDeliverable()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var other = await TestAccounts.CreateAsync(factory);
        var token = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);

        Assert.Null(await CheckAsync(account.Id, AccountTokenPurpose.Invitation, token));
        Assert.Null(await CheckAsync(other.Id, AccountTokenPurpose.PasswordReset, token));
        Assert.Null(await CheckAsync(account.Id, AccountTokenPurpose.PasswordReset, token[..42]));
        Assert.Null(await CheckAsync(account.Id, AccountTokenPurpose.PasswordReset, Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32))));
        Assert.Null(await CheckAsync(account.Id, AccountTokenPurpose.EmailVerification, token));
        Assert.NotNull(await CheckAsync(account.Id, AccountTokenPurpose.PasswordReset, token)); // the control
    }

    [Theory]
    [InlineData("UPDATE identity.users SET status = 'Blocked' WHERE id = '{0}'")]
    [InlineData("UPDATE identity.users SET status = 'Disabled' WHERE id = '{0}'")]
    [InlineData("UPDATE identity.users SET email_confirmed = false WHERE id = '{0}'")]
    [InlineData("UPDATE identity.users SET password_hash = NULL WHERE id = '{0}'")]
    [InlineData("UPDATE identity.users SET is_deleted = true WHERE id = '{0}'")]
    public async Task AResetForAnAccountThatNoLongerQualifies_IsNotDeliverable(string change)
    {
        var account = await TestAccounts.CreateAsync(factory);
        var token = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);

        _db.Execute(string.Format(System.Globalization.CultureInfo.InvariantCulture, change, account.Id));

        Assert.Null(await CheckAsync(account.Id, AccountTokenPurpose.PasswordReset, token));
    }

    [Theory]
    [InlineData("UPDATE identity.users SET status = 'Blocked' WHERE id = '{0}'")]
    [InlineData("UPDATE identity.users SET email_confirmed = true WHERE id = '{0}'")]
    [InlineData("UPDATE identity.users SET password_hash = 'x' WHERE id = '{0}'")]
    public async Task AnInvitationThatIsNoLongerPending_IsNotDeliverable(string change)
    {
        var invited = await TestAccounts.CreateAsync(factory, password: null, emailConfirmed: false);
        var token = await IssueAsync(invited.Id, AccountTokenPurpose.Invitation);

        _db.Execute(string.Format(System.Globalization.CultureInfo.InvariantCulture, change, invited.Id));

        Assert.Null(await CheckAsync(invited.Id, AccountTokenPurpose.Invitation, token));
    }

    private async Task<string> IssueAsync(Guid userId, AccountTokenPurpose purpose)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        var issued = await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(ct => tokens.IssueAsync(userId, purpose, ct));
        return issued.Value;
    }

    private async Task<Guid?> ConsumeAsync(string token, AccountTokenPurpose purpose)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        return await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(ct => tokens.ConsumeAsync(token, purpose, ct));
    }

    private async Task<AccountEmailRecipient?> CheckAsync(Guid userId, AccountTokenPurpose purpose, string token)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IAccountTokenDispatchCheck>().FindRecipientAsync(userId, purpose, token);
    }
}

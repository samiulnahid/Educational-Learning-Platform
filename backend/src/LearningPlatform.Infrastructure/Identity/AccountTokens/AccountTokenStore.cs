using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity.Sessions;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LearningPlatform.Infrastructure.Identity.AccountTokens;

/// <summary>
/// <see cref="IAccountTokenStore"/> over <c>identity.account_tokens</c> (S1.4c). All times come from
/// <see cref="TimeProvider"/>; nothing is saved here (the caller's transaction commits the token with its
/// audit event).
/// <list type="bullet">
/// <item><b>Issue:</b> lock the user's row, supersede every unconsumed, unexpired token of the same user and
/// purpose (<c>consumed_at = now</c>, approved Option A), stage the new token (hash only).</item>
/// <item><b>Consume:</b> lock the owner's user row first (the same lock order as issuing, S1.4d), then one
/// conditional statement,
/// <c>UPDATE … SET consumed_at = @now WHERE token_hash = @hash AND purpose = @purpose AND consumed_at IS NULL
/// AND expires_at &gt; @now RETURNING user_id</c>, so a token works once, only for its purpose.</item>
/// </list>
/// </summary>
internal sealed class AccountTokenStore(AppDbContext db, TimeProvider timeProvider, AccountTokenSettings settings) : IAccountTokenStore
{
    public async Task<IssuedAccountToken> IssueAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var purposeName = purpose.ToString();

        // Concurrent issues for one user wait here, so the second one supersedes the first's committed token.
        await db.Database.ExecuteSqlAsync($"SELECT id FROM identity.users WHERE id = {userId} FOR UPDATE", cancellationToken);

        var now = timeProvider.GetUtcNow();
        var superseded = await db.Database.ExecuteSqlAsync(
            $"UPDATE identity.account_tokens SET consumed_at = {now} WHERE user_id = {userId} AND purpose = {purposeName} AND consumed_at IS NULL AND expires_at > {now}",
            cancellationToken);

        var (value, hash) = OpaqueToken.Create();
        var expiresAt = now.Add(settings.LifetimeOf(purpose));
        db.Set<AccountToken>().Add(new AccountToken(userId, purpose, hash, now, expiresAt));
        return new IssuedAccountToken(value, expiresAt, superseded);
    }

    public async Task<Guid?> ConsumeAsync(string? token, AccountTokenPurpose purpose, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var hash = OpaqueToken.HashOf(token);
        if (hash is null)
        {
            return null;
        }

        var purposeName = purpose.ToString();

        // Lock order (S1.4d): the user's row before the token row, as IssueAsync does. Without it, a reset
        // (token row, then user row) and a concurrent forgot-password for the same user (user row, then token
        // rows) could deadlock. The lookup is only a hint; the conditional UPDATE below decides.
        var owners = await db.Database
            .SqlQuery<Guid>($"SELECT user_id AS \"Value\" FROM identity.account_tokens WHERE token_hash = {hash} AND purpose = {purposeName}")
            .ToListAsync(cancellationToken);
        if (owners.Count != 1)
        {
            return null;
        }

        await db.Database.ExecuteSqlAsync($"SELECT id FROM identity.users WHERE id = {owners[0]} FOR UPDATE", cancellationToken);

        var now = timeProvider.GetUtcNow();
        var users = await db.Database
            .SqlQuery<Guid>(
                $"UPDATE identity.account_tokens SET consumed_at = {now} WHERE token_hash = {hash} AND purpose = {purposeName} AND consumed_at IS NULL AND expires_at > {now} RETURNING user_id AS \"Value\"")
            .ToListAsync(cancellationToken);
        return users.Count == 1 ? users[0] : null;
    }

    public async Task<int> SupersedeAllAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();

        // The caller already holds the user's row lock (user first, then tokens, as everywhere).
        var now = timeProvider.GetUtcNow();
        return await db.Database.ExecuteSqlAsync(
            $"UPDATE identity.account_tokens SET consumed_at = {now} WHERE user_id = {userId} AND consumed_at IS NULL AND expires_at > {now}",
            cancellationToken);
    }

    public async Task<int> SupersedeAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var now = timeProvider.GetUtcNow();
        var purposeName = purpose.ToString();
        return await db.Database.ExecuteSqlAsync(
            $"UPDATE identity.account_tokens SET consumed_at = {now} WHERE user_id = {userId} AND purpose = {purposeName} AND consumed_at IS NULL AND expires_at > {now}",
            cancellationToken);
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Account tokens must be issued and consumed inside ITransactionRunner.");
        }
    }
}

/// <summary>
/// Section <c>AccountTokens</c>: token lifetimes (approved S1.4: password reset 60 minutes, invitation 7 days,
/// email verification 24 hours, reserved). Each must be greater than zero; checked when the host starts.
/// </summary>
public sealed class AccountTokenOptions
{
    public const string SectionName = "AccountTokens";

    public int PasswordResetMinutes { get; set; } = 60;

    public int InvitationDays { get; set; } = 7;

    public int EmailVerificationHours { get; set; } = 24;

    internal static void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AccountTokenOptions>()
            .Bind(configuration.GetSection(SectionName))
            .Validate(o => o.PasswordResetMinutes > 0 && o.InvitationDays > 0 && o.EmailVerificationHours > 0,
                "AccountTokens:PasswordResetMinutes, InvitationDays and EmailVerificationHours must be greater than 0.")
            .ValidateOnStart();
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<AccountTokenOptions>>().Value;
            return new AccountTokenSettings(
                TimeSpan.FromMinutes(options.PasswordResetMinutes),
                TimeSpan.FromDays(options.InvitationDays),
                TimeSpan.FromHours(options.EmailVerificationHours));
        });
        services.AddScoped<IAccountTokenStore, AccountTokenStore>();
    }
}

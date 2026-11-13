using LearningPlatform.Application.Identity.TwoFactor;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity.Sessions;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.TwoFactor;

/// <summary>
/// <see cref="ITwoFactorChallengeStore"/> over <c>identity.two_factor_challenges</c> (S2.5-3). All times come from
/// <see cref="TimeProvider"/>; nothing is saved here (the caller's transaction commits the challenge with its audit
/// event). Values are <see cref="OpaqueToken"/>s: 256 random bits, only the SHA-256 is stored.
/// <list type="bullet">
/// <item><b>Issue:</b> supersede every unconsumed challenge of the user (<c>consumed_at = now</c>), then stage the new one
/// with the SHA-256 of the user's current security stamp (the tracked user, so a stamp change made earlier in the same
/// unit of work counts).</item>
/// <item><b>Consume:</b> lock the owner's user row first (the same lock order as every other user operation), then one
/// conditional statement, <c>UPDATE … SET consumed_at = @now WHERE token_hash = @hash AND purpose = @purpose AND
/// consumed_at IS NULL AND expires_at &gt; @now RETURNING …</c>: a challenge works once, only for its purpose.</item>
/// </list>
/// </summary>
internal sealed class TwoFactorChallengeStore(AppDbContext db, TimeProvider timeProvider) : ITwoFactorChallengeStore
{
    public async Task<IssuedTwoFactorChallenge> IssueAsync(
        Guid userId,
        TwoFactorChallengePurpose purpose,
        DateTimeOffset expiresAt,
        string? protectedPendingSecret,
        CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var user = await db.Users.FindAsync([userId], cancellationToken)
            ?? throw new InvalidOperationException("A challenge can only be issued for an existing user.");
        if (string.IsNullOrEmpty(user.SecurityStamp))
        {
            throw new InvalidOperationException("A challenge requires a user with a security stamp.");
        }

        await SupersedeAllAsync(userId, cancellationToken);

        var now = timeProvider.GetUtcNow();
        var (value, hash) = OpaqueToken.Create();
        db.Set<TwoFactorChallenge>().Add(new TwoFactorChallenge(
            userId, purpose, hash, SecurityStampHash.Compute(user.SecurityStamp), protectedPendingSecret, now, expiresAt));
        return new IssuedTwoFactorChallenge(value, purpose, expiresAt);
    }

    public async Task<ConsumedTwoFactorChallenge?> ConsumeAsync(string? value, TwoFactorChallengePurpose purpose, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var hash = OpaqueToken.HashOf(value);
        if (hash is null)
        {
            return null;
        }

        var purposeName = purpose.ToString();

        // Lock order: the owner's user row before the challenge row. The lookup is only a hint; the conditional UPDATE
        // below decides.
        var owners = await db.Database
            .SqlQuery<Guid>($"SELECT user_id AS \"Value\" FROM identity.two_factor_challenges WHERE token_hash = {hash} AND purpose = {purposeName}")
            .ToListAsync(cancellationToken);
        if (owners.Count != 1)
        {
            return null;
        }

        await db.Database.ExecuteSqlAsync($"SELECT id FROM identity.users WHERE id = {owners[0]} FOR UPDATE", cancellationToken);

        var now = timeProvider.GetUtcNow();
        var consumed = await db.Database
            .SqlQuery<Guid>(
                $"UPDATE identity.two_factor_challenges SET consumed_at = {now} WHERE token_hash = {hash} AND purpose = {purposeName} AND consumed_at IS NULL AND expires_at > {now} RETURNING id AS \"Value\"")
            .ToListAsync(cancellationToken);
        if (consumed.Count != 1)
        {
            return null;
        }

        var challengeId = consumed[0];
        var row = await db.Set<TwoFactorChallenge>().AsNoTracking()
            .Where(c => c.Id == challengeId)
            .Select(c => new { c.UserId, c.ExpiresAt, c.SecurityStampHash, c.PendingSecret })
            .SingleAsync(cancellationToken);
        var stamp = await db.Users.IgnoreQueryFilters().Where(u => u.Id == row.UserId).Select(u => u.SecurityStamp).SingleAsync(cancellationToken);
        return new ConsumedTwoFactorChallenge(row.UserId, row.ExpiresAt, SecurityStampHash.Matches(row.SecurityStampHash, stamp), row.PendingSecret);
    }

    public async Task<int> SupersedeAllAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var now = timeProvider.GetUtcNow();
        return await db.Database.ExecuteSqlAsync(
            $"UPDATE identity.two_factor_challenges SET consumed_at = {now} WHERE user_id = {userId} AND consumed_at IS NULL",
            cancellationToken);
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Two-factor challenges must be issued and consumed inside ITransactionRunner.");
        }
    }
}

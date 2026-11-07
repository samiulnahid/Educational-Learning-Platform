using LearningPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity;

/// <summary>
/// Identity's EF Core user store with auto-save turned off (decision D17). <c>UserManager</c> then
/// only stages changes in <see cref="AppDbContext"/>; the caller's unit of work or
/// <c>ITransactionRunner</c> saves them, so a user, its profile and its audit event are committed
/// together. Users only: Identity's role store is never registered.
/// </summary>
internal sealed class NoAutoSaveUserStore : UserOnlyStore<ApplicationUser, AppDbContext, Guid>
{
    public NoAutoSaveUserStore(AppDbContext context, IdentityErrorDescriber? describer = null)
        : base(context, describer)
    {
        AutoSaveChanges = false;
    }

    /// <summary>
    /// Like the base store, but safe for several updates in one unit of work (S1.3d). The base calls
    /// <c>Context.Attach(user)</c>, which for a user already tracked as modified resets it to unchanged and
    /// takes the current values as originals, including the concurrency stamp set by the previous,
    /// unsaved update. The save would then expect a stamp the database does not have and fail. Here an
    /// already tracked user is left as it is; its original concurrency stamp stays the loaded one.
    /// </summary>
    public override Task<IdentityResult> UpdateAsync(ApplicationUser user, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(user);

        if (Context.Entry(user).State == EntityState.Detached)
        {
            Context.Attach(user);
        }

        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        Context.Update(user);
        return Task.FromResult(IdentityResult.Success);
    }
}

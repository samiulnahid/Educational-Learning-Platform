using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LearningPlatform.IntegrationTests.Identity;

/// <summary>
/// Identity core services as registered in S1.2 (decision A) against the preserved
/// <c>Identity_Initial</c> schema: password policy and lockout (D15), the no-auto-save user store,
/// no role store and no token providers. Tests share one database, so each uses its own emails.
/// </summary>
public sealed class IdentityCoreServicesTests(ContainersApiFactory factory) : IClassFixture<ContainersApiFactory>
{
    [Fact]
    public async Task CreateAsync_NineCharacterPassword_IsRejectedAndNothingIsStored()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = NewUser();

        var result = await userManager.CreateAsync(user, "ninechars");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.Code == nameof(IdentityErrorDescriber.PasswordTooShort));
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().SaveChangesAsync();
        Assert.False(await UserExistsAsync(user.Email!));
    }

    [Fact]
    public async Task CreateAsync_TenLowerCaseCharacters_IsAcceptedButOnlySavedByTheUnitOfWork()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = NewUser();

        var result = await userManager.CreateAsync(user, "tenletters");

        Assert.True(result.Succeeded);
        Assert.False(await UserExistsAsync(user.Email!)); // the store does not save on its own

        await scope.ServiceProvider.GetRequiredService<AppDbContext>().SaveChangesAsync();

        Assert.True(await UserExistsAsync(user.Email!));
        await using var verify = factory.Services.CreateAsyncScope();
        var verifyManager = verify.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var stored = await verifyManager.FindByEmailAsync(user.Email!);
        Assert.NotNull(stored);
        Assert.True(await verifyManager.CheckPasswordAsync(stored, "tenletters"));
        Assert.False(await verifyManager.CheckPasswordAsync(stored, "wrongpassword"));
        Assert.True(stored.LockoutEnabled);
        Assert.Equal(AccountStatus.Active, stored.Status);
    }

    [Fact]
    public void Options_MatchTheApprovedPolicy_WithoutRolesOrTokenProviders()
    {
        using var scope = factory.Services.CreateScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<IdentityOptions>>().Value;
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        Assert.Equal(10, options.Password.RequiredLength);
        Assert.False(options.Password.RequireDigit || options.Password.RequireLowercase
            || options.Password.RequireUppercase || options.Password.RequireNonAlphanumeric);
        Assert.True(options.Lockout.AllowedForNewUsers);
        Assert.Equal(5, options.Lockout.MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromMinutes(15), options.Lockout.DefaultLockoutTimeSpan);
        Assert.True(options.User.RequireUniqueEmail);
        Assert.Empty(options.Tokens.ProviderMap);
        Assert.False(userManager.SupportsUserRole);
        Assert.True(userManager.SupportsUserLockout);
        Assert.True(userManager.SupportsUserPassword);
        Assert.Null(scope.ServiceProvider.GetService<RoleManager<IdentityRole<Guid>>>());
    }

    [Fact]
    public async Task CreateWithPasswordAsync_DuplicateEmail_ReturnsEmailTaken()
    {
        var email = $"dup-{Guid.NewGuid():N}@example.com";
        var account = new NewUserAccount(email, "First", SystemRoles.AcademicAdminId, null, EmailConfirmed: false);

        Assert.True((await CreateInTransactionAsync(account)).IsSuccess);
        var second = await CreateInTransactionAsync(account with { Email = email.ToUpperInvariant(), FullName = "Second" });

        Assert.True(second.IsFailure);
        Assert.Equal(IdentityErrorCodes.EmailTaken, second.Error!.Code);
    }

    /// <summary>
    /// Regression (S1.3d): several UserManager updates in one unit of work (e.g. failure count, lockout,
    /// re-hash) are all saved by the single commit. The base store's Attach made the second update
    /// fail the concurrency check.
    /// </summary>
    [Fact]
    public async Task SeveralUpdatesInOneUnitOfWork_AreAllSaved()
    {
        var user = NewUser();
        await using (var create = factory.Services.CreateAsyncScope())
        {
            await create.ServiceProvider.GetRequiredService<ITransactionRunner>()
                .ExecuteAsync(async _ => await create.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().CreateAsync(user, "tenletters"));
        }

        var lockoutEnd = DateTimeOffset.UtcNow.AddMinutes(15);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async _ =>
            {
                var tracked = await userManager.FindByIdAsync(user.Id.ToString());
                Assert.True((await userManager.AccessFailedAsync(tracked!)).Succeeded);
                Assert.True((await userManager.AccessFailedAsync(tracked!)).Succeeded);
                Assert.True((await userManager.SetLockoutEndDateAsync(tracked!, lockoutEnd)).Succeeded);
                Assert.True((await userManager.UpdateSecurityStampAsync(tracked!)).Succeeded);
            });
        }

        await using var verify = factory.Services.CreateAsyncScope();
        var stored = await verify.ServiceProvider.GetRequiredService<AppDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
        Assert.Equal(2, stored.AccessFailedCount);
        Assert.Equal(lockoutEnd.ToUnixTimeMilliseconds(), stored.LockoutEnd!.Value.ToUnixTimeMilliseconds());
        Assert.NotEqual(user.SecurityStamp, stored.SecurityStamp);
    }

    [Fact]
    public async Task LockAndCheckSuperAdminExistsAsync_OutsideATransaction_Throws()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccountService>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => accounts.LockAndCheckSuperAdminExistsAsync());
    }

    private async Task<LearningPlatform.Application.Common.Results.Result<Guid>> CreateInTransactionAsync(NewUserAccount account)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccountService>();
        return await scope.ServiceProvider.GetRequiredService<ITransactionRunner>()
            .ExecuteAsync(token => accounts.CreateWithPasswordAsync(account, "a-long-password", token));
    }

    private async Task<bool> UserExistsAsync(string email)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var normalized = email.ToUpperInvariant();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users
            .IgnoreQueryFilters()
            .AnyAsync(user => user.NormalizedEmail == normalized);
    }

    private static ApplicationUser NewUser() =>
        new($"core-{Guid.NewGuid():N}@example.com", "Core Services", SystemRoles.AcademicAdminId, null);
}

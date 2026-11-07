using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.Infrastructure.Identity;

/// <summary>
/// ASP.NET Core Identity's core services (security-zone §4): <c>UserManager</c>, password hashing,
/// the password and user validators and lockout, with the approved defaults (decision D15).
/// Deliberately not registered here: roles (the platform has its own role table), sign-in, cookies,
/// JWT and token providers. Those belong to later S1 milestones.
/// </summary>
internal static class IdentitySetup
{
    public const int PasswordMinimumLength = 10;
    public const int MaxFailedAccessAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public static void AddIdentityCoreServices(this IServiceCollection services)
    {
        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                // D15: at least 10 characters, no composition rules.
                options.Password.RequiredLength = PasswordMinimumLength;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 1;

                // D15: 5 failed sign-ins lock the account for 15 minutes.
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = MaxFailedAccessAttempts;
                options.Lockout.DefaultLockoutTimeSpan = LockoutDuration;

                // The email is the login identifier (D5).
                options.User.RequireUniqueEmail = true;

                // Matches the schema version fixed in AppDbContext.
                options.Stores.SchemaVersion = IdentitySchemaVersions.Version2;
            })
            .AddUserStore<NoAutoSaveUserStore>();
    }
}

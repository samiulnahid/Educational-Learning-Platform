using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Identity;

/// <summary>
/// The S1.1 identity schema against a migrated PostgreSQL container: seeded roles, constraints and
/// the transaction runner. Tests share one database, so each uses its own email addresses.
/// </summary>
public sealed class IdentitySchemaTests(ContainersApiFactory factory) : IClassFixture<ContainersApiFactory>
{
    [Fact]
    public async Task Roles_AreSeeded_WithTheFourFixedIdsAndNames()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var roles = await db.Set<Role>().OrderBy(role => role.Id).Select(role => new { role.Id, role.Name }).ToListAsync();

        Assert.Equal(SystemRoles.All.Select(role => new { role.Id, role.Name }), roles);
    }

    [Fact]
    public async Task TransactionRunner_UserAndProfile_AreSavedTogetherWithAuditColumns()
    {
        var creator = NewUser(SystemRoles.AcademicAdminId);
        var student = NewUser(SystemRoles.StudentId);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(_ =>
            {
                db.Users.AddRange(creator, student);
                db.Set<StudentProfile>().Add(new StudentProfile(student.Id, creator.Id));
                return Task.CompletedTask;
            });
        }

        await using var verify = factory.Services.CreateAsyncScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await verifyDb.Users.AsNoTracking().SingleAsync(user => user.Id == student.Id);
        var profile = await verifyDb.Set<StudentProfile>().AsNoTracking().SingleAsync(p => p.UserId == student.Id);

        Assert.Equal(AccountStatus.Active, stored.Status);
        Assert.NotEqual(default, stored.CreatedAt);
        Assert.Equal(creator.Id, profile.CreatedByUserId);
        Assert.NotEqual(default, profile.CreatedAt);
    }

    [Fact]
    public async Task TransactionRunner_OperationThrows_CommitsNothing()
    {
        var user = NewUser(SystemRoles.AcademicAdminId);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var runner = scope.ServiceProvider.GetRequiredService<ITransactionRunner>();

            await Assert.ThrowsAsync<InvalidOperationException>(() => runner.ExecuteAsync(async token =>
            {
                db.Users.Add(user);
                await db.SaveChangesAsync(token); // written inside the transaction...
                throw new InvalidOperationException("simulated failure"); // ...then rolled back
            }));
            Assert.Empty(db.ChangeTracker.Entries());
        }

        await using var verify = factory.Services.CreateAsyncScope();
        Assert.False(await verify.ServiceProvider.GetRequiredService<AppDbContext>().Users.AnyAsync(u => u.Id == user.Id));
    }

    [Fact]
    public async Task Users_DuplicateEmail_IsRejected()
    {
        var email = UniqueEmail();
        await SaveAsync(NewUser(SystemRoles.AcademicAdminId, email));

        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(NewUser(SystemRoles.AcademicAdminId, email)));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, SqlState(exception));
    }

    [Fact]
    public async Task Users_UnknownRoleOrLanguage_IsRejectedByForeignKeys()
    {
        var unknownRole = await Assert.ThrowsAsync<DbUpdateException>(() => SaveAsync(NewUser(Guid.NewGuid())));
        var unknownLanguage = await Assert.ThrowsAsync<DbUpdateException>(() =>
            SaveAsync(NewUser(SystemRoles.AcademicAdminId, preferredLanguageCode: "fr")));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, SqlState(unknownRole));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, SqlState(unknownLanguage));
    }

    [Fact]
    public async Task Users_InvalidStatus_IsRejectedByCheckConstraint()
    {
        var user = NewUser(SystemRoles.AcademicAdminId);
        await SaveAsync(user);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var exception = await Assert.ThrowsAsync<PostgresException>(() =>
            db.Database.ExecuteSqlAsync($"UPDATE identity.users SET status = 'Unknown' WHERE id = {user.Id}"));

        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
    }

    [Fact]
    public async Task AccountTokens_HashOfWrongLength_IsRejectedByCheckConstraint()
    {
        var user = NewUser(SystemRoles.AcademicAdminId);
        await SaveAsync(user);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var exception = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlAsync($"""
            INSERT INTO identity.account_tokens (id, user_id, purpose, token_hash, created_at, expires_at)
            VALUES ({Guid.NewGuid()}, {user.Id}, 'Invitation', {new byte[16]}, now(), now() + interval '1 day')
            """));

        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
    }

    private async Task SaveAsync(ApplicationUser user)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Users.Add(user);
        await db.SaveChangesAsync();
    }

    private static ApplicationUser NewUser(Guid roleId, string? email = null, string? preferredLanguageCode = null)
    {
        email ??= UniqueEmail();
        return new ApplicationUser(email, "Test User", roleId, preferredLanguageCode)
        {
            NormalizedEmail = email.ToUpperInvariant(),
            NormalizedUserName = email.ToUpperInvariant(),
        };
    }

    private static string UniqueEmail() => $"user-{Guid.NewGuid():N}@example.test";

    private static string? SqlState(DbUpdateException exception) => (exception.InnerException as PostgresException)?.SqlState;
}

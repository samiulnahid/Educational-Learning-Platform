using System.Net;
using System.Security.Claims;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Identity;

/// <summary>Own container: one test migrates this database down and up again.</summary>
public sealed class StudentDeclaredClassApiFactory : ContainersApiFactory;

/// <summary>
/// S4.1 (S4-D15, S4-D3R, constraint 6R): the Student's <b>declared</b> class, <c>identity.student_profiles.declared_class_id</c>.
/// It is nullable, references only the canonical <c>academic.classes</c> and is descriptive only: it never grants
/// academic access and has no effect on the class scope. Against a DISPOSABLE database only.
/// </summary>
public sealed class StudentDeclaredClassTests(StudentDeclaredClassApiFactory factory) : IClassFixture<StudentDeclaredClassApiFactory>
{
    private const string PreviousMigration = "20261119050312_Identity_PermissionRoleEligibility";
    private const string DeclaredClassMigration = "20261119111027_Identity_StudentDeclaredClass";
    private const string ForeignKey = "fk_student_profiles_classes_declared_class_id";

    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class7 = AcademicReferenceData.ClassId(7);

    private TestDatabase Db => new(factory.PostgresConnectionString);

    [Fact]
    public async Task NewStudentProfile_WithoutADeclaredClass_IsStoredAsNull()
    {
        var student = await SaveStudentAsync(declaredClassId: null);

        Assert.Null(await ReadDeclaredClassAsync(student));
        Assert.Equal("<null>", Db.Single($"SELECT declared_class_id FROM identity.student_profiles WHERE user_id = '{student}'"));
    }

    [Fact]
    public async Task DeclaredClass_ACanonicalClass_IsStored_AndCanBeCleared()
    {
        var student = await SaveStudentAsync(Class7);
        Assert.Equal(Class7, await ReadDeclaredClassAsync(student));

        await UpdateProfileAsync(student, profile => profile.DeclareClass(null));

        Assert.Null(await ReadDeclaredClassAsync(student));
    }

    [Fact]
    public async Task DeclaredClass_AnUnknownClassId_IsRejectedByTheForeignKey_AndNothingIsStored()
    {
        var unknown = Guid.NewGuid();

        var failure = await Assert.ThrowsAsync<DbUpdateException>(() => SaveStudentAsync(unknown));

        var postgres = Assert.IsType<PostgresException>(failure.InnerException);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, postgres.SqlState);
        Assert.Equal(ForeignKey, postgres.ConstraintName);
        Assert.Equal("0", Db.Single($"SELECT count(*) FROM identity.student_profiles WHERE declared_class_id = '{unknown}'"));
    }

    [Fact]
    public async Task DeclaredClass_AnUnknownClassIdThroughDirectSql_IsRejected()
    {
        var student = await SaveStudentAsync(declaredClassId: null);

        var failure = Assert.Throws<PostgresException>(() =>
            Db.Execute($"UPDATE identity.student_profiles SET declared_class_id = '{Guid.NewGuid()}' WHERE user_id = '{student}'"));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, failure.SqlState);
        Assert.Equal(ForeignKey, failure.ConstraintName);
        Assert.Null(await ReadDeclaredClassAsync(student));
    }

    [Fact]
    public void Schema_DeclaredClass_IsANullableUuid_WithARestrictForeignKeyToTheCanonicalClasses()
    {
        Assert.Equal(
            ["uuid|YES"],
            Db.Column(
                "SELECT data_type || '|' || is_nullable FROM information_schema.columns " +
                "WHERE table_schema = 'identity' AND table_name = 'student_profiles' AND column_name = 'declared_class_id'"));

        // confdeltype 'r' = RESTRICT; the only referenced table is the canonical academic.classes (no duplicate class).
        Assert.Equal(
            ["academic.classes|r|declared_class_id"],
            Db.Column(
                "SELECT c.confrelid::regclass::text || '|' || c.confdeltype::text || '|' || a.attname FROM pg_constraint c " +
                "JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY (c.conkey) " +
                $"WHERE c.conname = '{ForeignKey}'"));
        Assert.Equal(
            ["ix_student_profiles_declared_class_id"],
            Db.Column(
                "SELECT indexname FROM pg_indexes WHERE schemaname = 'identity' AND tablename = 'student_profiles' " +
                "AND indexdef LIKE '%(declared_class_id)%'"));
    }

    [Fact]
    public async Task DeletingADeclaredClass_IsRestricted()
    {
        var student = await SaveStudentAsync(Class6);

        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var delete = new NpgsqlCommand($"DELETE FROM academic.classes WHERE id = '{Class6}'", connection, transaction);

        var failure = await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync());
        await transaction.RollbackAsync();

        // ON DELETE RESTRICT reports restrict_violation (23001), immediately and not deferrable.
        Assert.Equal(PostgresErrorCodes.RestrictViolation, failure.SqlState);
        Assert.Equal(ForeignKey, failure.ConstraintName);
        Assert.Equal(Class6, await ReadDeclaredClassAsync(student));
        Assert.Equal("8", Db.Single("SELECT count(*) FROM academic.classes"));
    }

    [Fact]
    public async Task Migration_ExistingProfilesGetNull_DownRemovesOnlyTheColumn_AndUpWorksAgain()
    {
        var creator = await SaveUserAsync(SystemRoles.AcademicAdminId);
        var student = await SaveUserAsync(SystemRoles.StudentId);

        await MigrateAsync(PreviousMigration);
        Assert.Equal("0", Db.Single(
            "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'identity' AND column_name = 'declared_class_id'"));
        Assert.Equal("0", Db.Single($"SELECT count(*) FROM pg_constraint WHERE conname = '{ForeignKey}'"));

        // A profile written before S4.1 (as by S1), without the column.
        Db.Execute(
            "INSERT INTO identity.student_profiles (user_id, created_by_user_id, created_at) " +
            $"VALUES ('{student}', '{creator}', now())");

        await MigrateAsync(null);

        // Both applied, in this order (later migrations, such as M4b, follow).
        Assert.Equal(
            [PreviousMigration, DeclaredClassMigration],
            Db.Column(
                "SELECT migration_id FROM public.__ef_migrations_history " +
                $"WHERE migration_id IN ('{PreviousMigration}', '{DeclaredClassMigration}') ORDER BY migration_id"));
        Assert.Equal("<null>", Db.Single($"SELECT declared_class_id FROM identity.student_profiles WHERE user_id = '{student}'"));
        Assert.Null(await ReadDeclaredClassAsync(student));
        await UpdateProfileAsync(student, profile => profile.DeclareClass(Class6));
        Assert.Equal(Class6, await ReadDeclaredClassAsync(student));
    }

    [Fact]
    public async Task StudentWithADeclaredClass_GetsNoAcademicAccess_LikeAStudentWithout()
    {
        var api = new AcademicTestClient(factory, factory.PostgresConnectionString);
        var declared = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        var without = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        var creator = await SaveUserAsync(SystemRoles.AcademicAdminId);
        await AddProfileAsync(declared.UserId, creator, Class6);
        await AddProfileAsync(without.UserId, creator, declaredClassId: null);

        foreach (var student in new[] { declared, without })
        {
            await AssertProblemAsync(await api.SendAsync(HttpMethod.Get, "/api/v1/academic/classes", student), HttpStatusCode.Forbidden, "auth.forbidden");
            await AssertProblemAsync(
                await api.SendAsync(HttpMethod.Get, $"/api/v1/academic/classes/{Class6}/subjects", student), HttpStatusCode.Forbidden, "auth.forbidden");
        }
    }

    [Fact]
    public async Task DeclaredClass_HasNoEffectOnTheClassScope()
    {
        // Guards S4-D3R for S4.2: the class scope of a Student must be the same with and without a declared class. (Until
        // S4.2 replaces the development scope, every authenticated session has every class; S4.2 adds approved access.)
        var creator = await SaveUserAsync(SystemRoles.AcademicAdminId);
        var declared = await SaveUserAsync(SystemRoles.StudentId);
        var without = await SaveUserAsync(SystemRoles.StudentId);
        await AddProfileAsync(declared, creator, Class6);
        await AddProfileAsync(without, creator, declaredClassId: null);

        var withDeclared = await ScopeOfAsync(declared);
        var withoutDeclared = await ScopeOfAsync(without);

        Assert.Equal(withoutDeclared, withDeclared);
    }

    /// <summary>The Student's class scope as a comparable text: all classes, the class ids, and access to Classes 6 and 7.</summary>
    private async Task<string> ScopeOfAsync(Guid studentId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var claims = new[]
        {
            new Claim(AccessTokenClaims.Subject, studentId.ToString()),
            new Claim(AccessTokenClaims.SessionId, Guid.NewGuid().ToString()),
            new Claim(AccessTokenClaims.Role, SystemRoles.Student),
        };
        accessor.HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "s4.1-test")),
            RequestServices = scope.ServiceProvider,
        };
        try
        {
            Assert.True(scope.ServiceProvider.GetRequiredService<ICurrentUser>().IsAuthenticated);
            var classAccess = scope.ServiceProvider.GetRequiredService<IClassAccessService>();
            var classScope = await classAccess.GetScopeAsync();
            return string.Join(
                "|",
                classScope.AllClasses,
                string.Join(",", classScope.ClassIds.Order()),
                await classAccess.CanAccessClassAsync(Class6),
                await classAccess.CanAccessClassAsync(Class7));
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    private async Task<Guid> SaveStudentAsync(Guid? declaredClassId)
    {
        var creator = await SaveUserAsync(SystemRoles.AcademicAdminId);
        var student = await SaveUserAsync(SystemRoles.StudentId);
        await AddProfileAsync(student, creator, declaredClassId);
        return student;
    }

    private async Task<Guid> SaveUserAsync(Guid roleId)
    {
        var user = new LearningPlatform.Infrastructure.Identity.ApplicationUser($"s41-{Guid.NewGuid():N}@example.com", "S4.1 Test", roleId, null);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(_ =>
        {
            db.Users.Add(user);
            return Task.CompletedTask;
        });
        return user.Id;
    }

    private async Task AddProfileAsync(Guid studentId, Guid creatorId, Guid? declaredClassId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var profile = new StudentProfile(studentId, creatorId);
        profile.DeclareClass(declaredClassId);
        await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(_ =>
        {
            db.Set<StudentProfile>().Add(profile);
            return Task.CompletedTask;
        });
    }

    private async Task UpdateProfileAsync(Guid studentId, Action<StudentProfile> change)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async token =>
        {
            var profile = await db.Set<StudentProfile>().SingleAsync(p => p.UserId == studentId, token);
            change(profile);
        });
    }

    private async Task<Guid?> ReadDeclaredClassAsync(Guid studentId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<StudentProfile>()
            .AsNoTracking()
            .Where(profile => profile.UserId == studentId)
            .Select(profile => profile.DeclaredClassId)
            .SingleAsync();
    }

    private async Task MigrateAsync(string? target)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>().MigrateAsync(target);
    }
}

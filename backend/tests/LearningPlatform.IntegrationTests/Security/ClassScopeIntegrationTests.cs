using System.Data.Common;
using System.Net;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Counts the SQL statements that read the class-access tables (test host only).</summary>
public sealed class ClassAccessQueryCounter : DbCommandInterceptor
{
    private int _count;

    public int Count => Volatile.Read(ref _count);

    public void Reset() => Interlocked.Exchange(ref _count, 0);

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        Record(command);
        return base.ReaderExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Record(command);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    private void Record(DbCommand command)
    {
        if (command.CommandText.Contains("user_class_access", StringComparison.Ordinal)
            || command.CommandText.Contains("student_class_access", StringComparison.Ordinal))
        {
            Interlocked.Increment(ref _count);
        }
    }
}

/// <summary>A fixed clock for the read queries' account condition (test only).</summary>
public sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

/// <summary>Own container, with the query counter added to the production DbContext configuration.</summary>
public sealed class ClassScopeApiFactory : ContainersApiFactory
{
    public ClassAccessQueryCounter Counter { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(Counter)));
    }
}

/// <summary>
/// S4.2: the real class scope end to end, against a DISPOSABLE database with real sessions: every role and account
/// state, the conditions of the read queries (owner decision D2), the composition of the API host, one scope query per
/// request, and next-request semantics for grants and revocations (S4-D8). The Worker's composition is covered by
/// <c>WorkerCompositionTests</c>.
/// </summary>
public sealed class ClassScopeIntegrationTests(ClassScopeApiFactory factory) : IClassFixture<ClassScopeApiFactory>
{
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class7 = AcademicReferenceData.ClassId(7);
    private static readonly Guid Class8 = AcademicReferenceData.ClassId(8);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private TestDatabase Db => new(factory.PostgresConnectionString);

    // ---- composition ---------------------------------------------------------------------------------------------

    [Fact]
    public void ApiHost_ResolvesTheRealClassScope_AndTheDevelopmentImplementationIsGone()
    {
        using var scope = factory.Services.CreateScope();

        Assert.IsType<ClassAccessService>(scope.ServiceProvider.GetRequiredService<IClassAccessService>());
        Assert.Equal("ClassAccessReadQueries", scope.ServiceProvider.GetRequiredService<IClassAccessReadQueries>().GetType().Name);
        Assert.DoesNotContain(
            new[] { typeof(ClassAccessService).Assembly, typeof(AppDbContext).Assembly }.SelectMany(assembly => assembly.GetTypes()),
            type => type.Name == "UnscopedClassAccessService");
    }

    [Fact]
    public async Task WithoutARequest_ThereIsNoProfile_AndNoClass()
    {
        await using var scope = factory.Services.CreateAsyncScope();

        Assert.Same(ClassScope.None, await scope.ServiceProvider.GetRequiredService<IClassAccessService>().GetScopeAsync());
    }

    // ---- the scope of every role ---------------------------------------------------------------------------------

    [Fact]
    public async Task SuperAdmin_HasEveryClass_WithoutRows_AndWithoutAQuery()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        factory.Counter.Reset();

        var scope = await TestClassAccess.ScopeOfAsync(factory, superAdmin);

        Assert.True(scope.AllClasses);
        Assert.Equal(0, factory.Counter.Count);
        Assert.Equal("0", Db.Single($"SELECT count(*) FROM identity.user_class_access WHERE user_id = '{superAdmin.UserId}'"));
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    public async Task Staff_HaveNoClassWithoutAssignments_AndExactlyTheirAssignmentsOtherwise(string role)
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var unassigned = await TestSessions.CreateAsync(factory, role);
        var assigned = await TestSessions.CreateAsync(factory, role);
        TestClassAccess.Assign(Db, assigned, superAdmin.UserId, Class6, Class9);

        Assert.Same(ClassScope.None, await TestClassAccess.ScopeOfAsync(factory, unassigned)); // default deny (S4-D4)
        var scope = await TestClassAccess.ScopeOfAsync(factory, assigned);
        Assert.False(scope.AllClasses);
        Assert.Equal([Class6, Class9], scope.ClassIds.Order());
    }

    [Fact]
    public async Task Student_HasExactlyItsApprovedClasses_NeverRevokedDeclaredOrExtraOnes()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.ConfirmEmail(Db, student.UserId);
        TestClassAccess.Approve(Db, student.UserId, superAdmin.UserId, Class7, Class8);
        TestClassAccess.Revoke(Db, student.UserId, superAdmin.UserId, Class8);
        // A profile with a declared class (6) and a primary class (7, one of the approved): neither adds anything.
        Db.Execute(
            "INSERT INTO identity.student_profiles (user_id, created_by_user_id, created_at, declared_class_id, primary_class_id) " +
            $"VALUES ('{student.UserId}', '{superAdmin.UserId}', now(), '{Class6}', '{Class7}')");

        var scope = await TestClassAccess.ScopeOfAsync(factory, student);

        Assert.False(scope.AllClasses);
        Assert.Equal([Class7], scope.ClassIds);
    }

    [Fact]
    public async Task Student_WithOnlyRevokedAccess_OrOnlyADeclaredClass_HasNoClass()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var revoked = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        var declared = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        foreach (var student in new[] { revoked, declared })
        {
            TestClassAccess.ConfirmEmail(Db, student.UserId);
        }

        TestClassAccess.Approve(Db, revoked.UserId, superAdmin.UserId, Class7);
        TestClassAccess.Revoke(Db, revoked.UserId, superAdmin.UserId, Class7);
        Db.Execute(
            "INSERT INTO identity.student_profiles (user_id, created_by_user_id, created_at, declared_class_id) " +
            $"VALUES ('{declared.UserId}', '{superAdmin.UserId}', now(), '{Class6}')");

        Assert.Same(ClassScope.None, await TestClassAccess.ScopeOfAsync(factory, revoked));
        Assert.Same(ClassScope.None, await TestClassAccess.ScopeOfAsync(factory, declared));
    }

    [Fact]
    public async Task Student_WithoutAConfirmedEmail_HasNoClass_DespiteApprovedAccess()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student); // email not confirmed
        TestClassAccess.Approve(Db, student.UserId, superAdmin.UserId, Class7);

        Assert.Same(ClassScope.None, await TestClassAccess.ScopeOfAsync(factory, student));

        TestClassAccess.ConfirmEmail(Db, student.UserId);
        Assert.Equal([Class7], (await TestClassAccess.ScopeOfAsync(factory, student)).ClassIds);
    }

    // ---- the read queries' account conditions (D2) ---------------------------------------------------------------

    [Fact]
    public async Task ReadQueries_AgreeWithTheDomainAccountRule_ForEveryStatusDeletionAndSuspensionEnd_AndKeepTheRows()
    {
        // The SQL account condition duplicates AccountAccess (owner decision D2). The expectation is computed by the
        // domain rule itself, for every AccountStatus, deleted or not, and a suspension end before, exactly at and after
        // "now". The read query takes "now" from its TimeProvider (not the database clock), so a fixed time makes the
        // boundary exact and the test free of timing assumptions.
        var now = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
        var superAdmin = await TestSessions.CreateAsync(factory);
        var staff = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.Assign(Db, staff, superAdmin.UserId, Class6);
        TestClassAccess.ConfirmEmail(Db, student.UserId);
        TestClassAccess.Approve(Db, student.UserId, superAdmin.UserId, Class7);

        var mismatches = new List<string>();
        var cases = 0;
        foreach (var status in Enum.GetValues<AccountStatus>())
        {
            foreach (var suspendedUntil in new DateTimeOffset?[] { null, now.AddSeconds(-1), now, now.AddSeconds(1) })
            {
                foreach (var isDeleted in new[] { false, true })
                {
                    cases++;
                    var until = suspendedUntil is { } value ? $"'{value:O}'::timestamptz" : "NULL";
                    var deletedAt = isDeleted ? $"'{now.AddDays(-1):O}'::timestamptz" : "NULL";
                    Db.Execute(
                        $"UPDATE identity.users SET status = '{status}', suspended_until = {until}, " +
                        $"is_deleted = {(isDeleted ? "true" : "false")}, deleted_at = {deletedAt} " +
                        $"WHERE id IN ('{staff.UserId}', '{student.UserId}')");

                    var expected = !isDeleted && AccountAccess.IsAllowed(status, suspendedUntil, now);
                    await using var scope = factory.Services.CreateAsyncScope();
                    var registered = scope.ServiceProvider.GetRequiredService<IClassAccessReadQueries>();
                    var reads = (IClassAccessReadQueries)ActivatorUtilities.CreateInstance(
                        scope.ServiceProvider, registered.GetType(), new FixedTimeProvider(now));

                    foreach (var (name, account, basis, classId) in new[]
                    {
                        ("staff", await reads.GetStaffAssignmentsAsync(staff.UserId, SystemRoles.AcademicAdminId),
                            ClassScopeBasis.StaffAssignments, Class6),
                        ("student", await reads.GetApprovedStudentAccessAsync(student.UserId),
                            ClassScopeBasis.ApprovedStudentAccess, Class7),
                    })
                    {
                        // The database result, both as returned and after the domain rules, must match the domain rule.
                        var granted = ClassScopeRules.Resolve(basis, account, now).Contains(classId);
                        if ((account is not null) != expected || granted != expected
                            || (account is not null && (account.Status != status || account.SuspendedUntil != suspendedUntil)))
                        {
                            mismatches.Add($"{name}: {status}, until {suspendedUntil?.ToString("O") ?? "none"}, deleted {isDeleted}: " +
                                $"expected {expected}, read {(account is null ? "nothing" : "the account")}, granted {granted}");
                        }
                    }
                }
            }
        }

        Assert.Equal(Enum.GetValues<AccountStatus>().Length * 4 * 2, cases);
        Assert.Empty(mismatches);

        // S4-D11: the stored rows are kept while the account is not usable.
        Assert.Equal("1|1", Db.Single(
            $"SELECT (SELECT count(*) FROM identity.user_class_access WHERE user_id = '{staff.UserId}') || '|' || " +
            $"(SELECT count(*) FROM identity.student_class_access WHERE student_user_id = '{student.UserId}')"));
    }

    [Fact]
    public async Task ReadQueries_RequireTheStatedRole_AndAStudentsConfirmedEmail()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var staff = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.Assign(Db, staff, superAdmin.UserId, Class6);
        TestClassAccess.Approve(Db, student.UserId, superAdmin.UserId, Class7); // email not confirmed

        await using var scope = factory.Services.CreateAsyncScope();
        var reads = scope.ServiceProvider.GetRequiredService<IClassAccessReadQueries>();

        Assert.Null(await reads.GetStaffAssignmentsAsync(staff.UserId, SystemRoles.MarketingId)); // not its role
        Assert.Null(await reads.GetStaffAssignmentsAsync(staff.UserId, SystemRoles.StudentId)); // not a staff role
        Assert.Null(await reads.GetStaffAssignmentsAsync(student.UserId, SystemRoles.AcademicAdminId));
        Assert.Null(await reads.GetApprovedStudentAccessAsync(staff.UserId)); // not a Student
        Assert.Null(await reads.GetApprovedStudentAccessAsync(student.UserId)); // email not confirmed
        Assert.Null(await reads.GetApprovedStudentAccessAsync(Guid.NewGuid()));
    }

    // ---- once per request, and from the next request on ----------------------------------------------------------

    [Fact]
    public async Task ResolvingAStaffScope_ReadsTheClassAccessTablesWithOneStatement()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var staff = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        TestClassAccess.Assign(Db, staff, superAdmin.UserId, Class6);

        factory.Counter.Reset();
        Assert.Equal([Class6], (await TestClassAccess.ScopeOfAsync(factory, staff)).ClassIds);

        Assert.Equal(1, factory.Counter.Count);
    }

    [Fact]
    public async Task ApiRequests_ReadTheScopeAtMostOnce_AndChangesApplyFromTheNextRequest()
    {
        var api = new AcademicTestClient(factory, factory.PostgresConnectionString);
        api.Reset();
        Db.Execute(
            "INSERT INTO identity.role_permissions (role_id, permission_id) " +
            $"VALUES ('{SystemRoles.AcademicAdminId}', '{Permissions.Catalog.Single(entry => entry.Code == Permissions.AcademicManage).Id}')");
        try
        {
            var superAdmin = await TestSessions.CreateAsync(factory);
            var editor = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
            var subjects = $"/api/v1/academic/classes/{Class6}/subjects";

            // Before the grant: 404, with one scope query.
            factory.Counter.Reset();
            await AssertProblemAsync(await api.SendAsync(HttpMethod.Get, subjects, editor), HttpStatusCode.NotFound, "academic.class.not_found");
            Assert.Equal(1, factory.Counter.Count);

            // Granted: the next request sees it.
            TestClassAccess.Assign(Db, editor, superAdmin.UserId, Class6);
            foreach (var path in new[] { "/api/v1/academic/classes", subjects })
            {
                factory.Counter.Reset();
                using var response = await api.SendAsync(HttpMethod.Get, path, editor);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal(1, factory.Counter.Count);
            }

            // Revoked: the next request no longer sees it.
            Db.Execute($"DELETE FROM identity.user_class_access WHERE user_id = '{editor.UserId}'");
            await AssertProblemAsync(await api.SendAsync(HttpMethod.Get, subjects, editor), HttpStatusCode.NotFound, "academic.class.not_found");

            // SuperAdmin: every class without any class-access query.
            factory.Counter.Reset();
            using (var all = await api.SendAsync(HttpMethod.Get, subjects, superAdmin))
            {
                Assert.Equal(HttpStatusCode.OK, all.StatusCode);
            }

            Assert.Equal(0, factory.Counter.Count);
        }
        finally
        {
            api.Reset();
        }
    }

    [Fact]
    public async Task StudentAccess_RevokedAndApprovedAgain_AppliesFromTheNextScope()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.ConfirmEmail(Db, student.UserId);
        TestClassAccess.Approve(Db, student.UserId, superAdmin.UserId, Class7);
        Assert.Equal([Class7], (await TestClassAccess.ScopeOfAsync(factory, student)).ClassIds);

        TestClassAccess.Revoke(Db, student.UserId, superAdmin.UserId, Class7);
        Assert.Same(ClassScope.None, await TestClassAccess.ScopeOfAsync(factory, student));

        Db.Execute(
            "UPDATE identity.student_class_access SET status = 'Approved', revoked_by = NULL, revoked_at = NULL, approved_at = now() " +
            $"WHERE student_user_id = '{student.UserId}' AND class_id = '{Class7}'");
        Assert.Equal([Class7], (await TestClassAccess.ScopeOfAsync(factory, student)).ClassIds);
    }
}

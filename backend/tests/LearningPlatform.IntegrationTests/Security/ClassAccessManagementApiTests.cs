using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container: these tests write class access, role permissions and a temporary audit trigger.</summary>
public sealed class ClassAccessManagementApiFactory : ContainersApiFactory;

/// <summary>
/// S4.3: <c>GET/PUT /api/v1/users/{id}/class-access</c> and the Student fields of <c>/me</c> and sign-in, end to end
/// against a DISPOSABLE database with real sessions: the authorization matrix, anti-forgery and Origin, the target rules,
/// validation, full-set replacement with one audit event in the same transaction, no-ops, next-request semantics on the
/// academic endpoints (level-specific 404s kept), Student approve/revoke/re-approve with the primary class, accounts that
/// hold access without being eligible (owner decision D-D), a failed audit write, and serialized concurrent updates.
/// </summary>
public sealed class ClassAccessManagementApiTests(ClassAccessManagementApiFactory factory) : IClassFixture<ClassAccessManagementApiFactory>
{
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class7 = AcademicReferenceData.ClassId(7);
    private static readonly Guid Class8 = AcademicReferenceData.ClassId(8);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    private TestDatabase Db => _api.Db;

    private static string PathOf(Guid userId) => $"/api/v1/users/{userId}/class-access";

    private Task<HttpResponseMessage> PutAsync(TestSessions.SignedIn? caller, Guid userId, params Guid[] classIds) =>
        _api.SendAsync(HttpMethod.Put, PathOf(userId), caller, new ReplaceClassAccessRequest(classIds));

    // ---- who may manage ----------------------------------------------------------------------------------------

    [Fact]
    public async Task OnlySuperAdmin_ReadsAndReplacesClassAccess_EveryoneElseIs401Or403_AndNothingChanges()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var target = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);

        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, PathOf(target.UserId), null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await AssertProblemAsync(await PutAsync(null, target.UserId, Class6), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        foreach (var role in new[] { SystemRoles.AcademicAdmin, SystemRoles.Marketing, SystemRoles.Student })
        {
            var caller = await TestSessions.CreateAsync(factory, role);
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, PathOf(target.UserId), caller), HttpStatusCode.Forbidden, "auth.forbidden");
            await AssertProblemAsync(await PutAsync(caller, target.UserId, Class6), HttpStatusCode.Forbidden, "auth.forbidden");
            await AssertProblemAsync(await PutAsync(caller, caller.UserId, Class6), HttpStatusCode.Forbidden, "auth.forbidden"); // not even for itself
        }

        Assert.Equal("0", Db.Single($"SELECT count(*) FROM identity.user_class_access WHERE user_id = '{target.UserId}'"));
        var read = await ReadAsync<UserClassAccessResponse>(await _api.SendAsync(HttpMethod.Get, PathOf(target.UserId), superAdmin));
        Assert.Equal((target.UserId, SystemRoles.AcademicAdmin), (read.UserId, read.Role));
        Assert.Empty(read.ClassIds);
    }

    [Fact]
    public async Task ThePermission_CanNeverBeMappedToAnotherRole_SoNoDelegationPathExists()
    {
        var permissionId = Permissions.Catalog.Single(entry => entry.Code == Permissions.UsersManageClassAccess).Id;
        foreach (var roleId in new[] { SystemRoles.AcademicAdminId, SystemRoles.MarketingId })
        {
            Assert.ThrowsAny<PostgresException>(() => Db.Execute(
                $"INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{roleId}', '{permissionId}')"));
        }

        // An AcademicAdmin holding every permission it may hold still cannot manage class access.
        _api.Reset();
        try
        {
            foreach (var entry in Permissions.Catalog.Where(entry => entry.IsDelegableTo(SystemRoles.AcademicAdminId)))
            {
                Db.Execute($"INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{SystemRoles.AcademicAdminId}', '{entry.Id}')");
            }

            var academic = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
            await AssertProblemAsync(await PutAsync(academic, academic.UserId, Class6), HttpStatusCode.Forbidden, "auth.forbidden");
        }
        finally
        {
            _api.Reset();
        }
    }

    [Fact]
    public async Task Put_NeedsTheAntiforgeryToken_AndAnAllowedOrigin()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var target = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        using var client = factory.CreateClient(new() { BaseAddress = TestFrontend.BaseAddress });
        var payload = new ReplaceClassAccessRequest([Class6]);

        using (var noCsrf = new HttpRequestMessage(HttpMethod.Put, PathOf(target.UserId)) { Content = JsonContent.Create(payload) })
        {
            noCsrf.Headers.Add("Origin", TestFrontend.Origin);
            noCsrf.Headers.Add("Cookie", superAdmin.Cookie);
            await AssertProblemAsync(await client.SendAsync(noCsrf), HttpStatusCode.Forbidden, "auth.csrf_invalid");
        }

        var csrf = await TestFrontend.FetchCsrfAsync(client, superAdmin.Cookie);
        using (var foreign = new HttpRequestMessage(HttpMethod.Put, PathOf(target.UserId)) { Content = JsonContent.Create(payload) })
        {
            foreign.Headers.Add("Origin", "https://evil.example");
            foreign.Headers.Add("Cookie", $"{superAdmin.Cookie}; {csrf.Cookie}");
            foreign.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
            await AssertProblemAsync(await client.SendAsync(foreign), HttpStatusCode.Forbidden, "auth.origin_invalid");
        }

        Assert.Equal("0", Db.Single($"SELECT count(*) FROM identity.user_class_access WHERE user_id = '{target.UserId}'"));
    }

    // ---- the target and the body -------------------------------------------------------------------------------

    [Fact]
    public async Task UnknownOrDeletedAccounts_Are404_SuperAdminAccountsIncludingTheCallersOwnAre422_InEnglishAndBangla()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var otherSuperAdmin = await TestSessions.CreateAsync(factory);
        var deleted = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        Db.Execute($"UPDATE identity.users SET is_deleted = true, deleted_at = now() WHERE id = '{deleted.UserId}'");

        foreach (var missing in new[] { Guid.NewGuid(), deleted.UserId })
        {
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, PathOf(missing), superAdmin), HttpStatusCode.NotFound, "identity.user.not_found");
            await AssertProblemAsync(await PutAsync(superAdmin, missing, Class6), HttpStatusCode.NotFound, "identity.user.not_found");
        }

        foreach (var target in new[] { superAdmin.UserId, otherSuperAdmin.UserId })
        {
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, PathOf(target), superAdmin), HttpStatusCode.UnprocessableEntity, "identity.class_access.superadmin_implicit");
            await AssertProblemAsync(await PutAsync(superAdmin, target, Class6), HttpStatusCode.UnprocessableEntity, "identity.class_access.superadmin_implicit");
        }

        var english = await AssertProblemAsync(
            await _api.SendAsync(HttpMethod.Put, PathOf(superAdmin.UserId), superAdmin, new ReplaceClassAccessRequest([Class6]), "en"),
            HttpStatusCode.UnprocessableEntity, "identity.class_access.superadmin_implicit");
        var bangla = await AssertProblemAsync(
            await _api.SendAsync(HttpMethod.Put, PathOf(superAdmin.UserId), superAdmin, new ReplaceClassAccessRequest([Class6]), "bn"),
            HttpStatusCode.UnprocessableEntity, "identity.class_access.superadmin_implicit");
        Assert.Equal("SuperAdmin has access to every class; its class access cannot be changed.", Detail(english));
        Assert.Equal("সুপার অ্যাডমিন সব শ্রেণিতে প্রবেশাধিকার পায়; এই অ্যাকাউন্টের শ্রেণির প্রবেশাধিকার পরিবর্তন করা যায় না।", Detail(bangla));
        Assert.Equal("0", Db.Single($"SELECT count(*) FROM identity.user_class_access WHERE granted_by = '{superAdmin.UserId}'"));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"classIds\":null}")]
    [InlineData("{\"classIds\":[\"00000000-0000-0000-0000-000000000000\"]}")]
    [InlineData("{\"classIds\":[\"0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b\"]}")] // not a canonical class
    [InlineData("{\"classIds\":[\"00000000-0000-7000-8000-000000001006\",\"00000000-0000-7000-8000-000000001006\"]}")]
    [InlineData("{\"classIds\":[\"00000000-0000-7000-8000-000000001005\",\"00000000-0000-7000-8000-000000001006\",\"00000000-0000-7000-8000-000000001007\",\"00000000-0000-7000-8000-000000001008\",\"00000000-0000-7000-8000-000000001009\",\"00000000-0000-7000-8000-000000001010\",\"00000000-0000-7000-8000-000000001011\",\"00000000-0000-7000-8000-000000001012\",\"00000000-0000-7000-8000-000000001012\"]}")]
    public async Task InvalidBodies_Are400_AndChangeNothing(string json)
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var target = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);

        await AssertProblemAsync(await _api.SendRawAsync(HttpMethod.Put, PathOf(target.UserId), superAdmin, json), HttpStatusCode.BadRequest, "validation.failed");

        Assert.Equal("0", Db.Single($"SELECT count(*) FROM identity.user_class_access WHERE user_id = '{target.UserId}'"));
        Assert.Empty(AuditsOf(target.UserId));
    }

    // ---- AcademicAdmin and Marketing ---------------------------------------------------------------------------

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    public async Task Staff_FullSetReplacement_IsAuditedInTheSameTransaction_AndANoOpWritesNothing(string role)
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var target = await TestSessions.CreateAsync(factory, role);
        var roleId = SystemRoles.All.Single(candidate => candidate.Name == role).Id;

        var first = await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, target.UserId, Class9, Class6));
        Assert.Equal((target.UserId, role), (first.UserId, first.Role));
        Assert.Equal([Class6, Class9], first.ClassIds); // grade order
        Assert.Equal(
            [$"{Class6}|{roleId}|{superAdmin.UserId}", $"{Class9}|{roleId}|{superAdmin.UserId}"],
            Db.Column($"SELECT class_id || '|' || role_id || '|' || granted_by FROM identity.user_class_access WHERE user_id = '{target.UserId}' ORDER BY class_id"));
        var audit = Assert.Single(AuditsOf(target.UserId));
        Assert.Equal(("identity.class_access_changed", "Success", superAdmin.UserId.ToString(), SystemRoles.SuperAdmin, "user"),
            (audit.Action, audit.Outcome, audit.ActorUserId, audit.ActorRole, audit.EntityType));
        Assert.Equal([Class6.ToString(), Class9.ToString()], audit.Values("added"));
        Assert.Empty(audit.Values("removed"));
        Assert.Equal(role, audit.Metadata.GetProperty("role").GetString());
        Assert.Equal(audit.TransactionId, Db.Single($"SELECT DISTINCT xmin::text FROM identity.user_class_access WHERE user_id = '{target.UserId}'"));

        var read = await ReadAsync<UserClassAccessResponse>(await _api.SendAsync(HttpMethod.Get, PathOf(target.UserId), superAdmin));
        Assert.Equal([Class6, Class9], read.ClassIds);

        // The same set again: 200, no write, no audit event.
        Assert.Equal([Class6, Class9], (await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, target.UserId, Class6, Class9))).ClassIds);
        Assert.Single(AuditsOf(target.UserId));

        Assert.Equal([Class7], (await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, target.UserId, Class7))).ClassIds);
        Assert.Equal([Class7.ToString()], AuditsOf(target.UserId)[1].Values("added"));
        Assert.Equal([Class6.ToString(), Class9.ToString()], AuditsOf(target.UserId)[1].Values("removed"));

        Assert.Empty((await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, target.UserId))).ClassIds);
        Assert.Equal("0", Db.Single($"SELECT count(*) FROM identity.user_class_access WHERE user_id = '{target.UserId}'"));
        Assert.Equal(3, AuditsOf(target.UserId).Count);
    }

    [Fact]
    public async Task Staff_AssignmentsApplyFromTheNextRequest_AndOutOfScopeItemsKeepTheLevelSpecific404()
    {
        _api.Reset();
        Db.Execute(
            "INSERT INTO identity.role_permissions (role_id, permission_id) " +
            $"VALUES ('{SystemRoles.AcademicAdminId}', '{Permissions.Catalog.Single(entry => entry.Code == Permissions.AcademicManage).Id}')");
        try
        {
            var superAdmin = await TestSessions.CreateAsync(factory);
            var editor = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
            var subject = _api.InsertSubject(Class6, "S43");
            var subjects = $"/api/v1/academic/classes/{Class6}/subjects";

            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, subjects, editor), HttpStatusCode.NotFound, "academic.class.not_found");

            await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, editor.UserId, Class6));
            using (var listed = await _api.SendAsync(HttpMethod.Get, subjects, editor))
            {
                Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
            }

            using (var read = await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/subjects/{subject}", editor))
            {
                Assert.Equal(HttpStatusCode.OK, read.StatusCode);
            }

            await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, editor.UserId));
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/subjects/{subject}", editor), HttpStatusCode.NotFound, "academic.subject.not_found");
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, subjects, editor), HttpStatusCode.NotFound, "academic.class.not_found");
        }
        finally
        {
            _api.Reset();
        }
    }

    // ---- Students ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Student_ApproveRevokeAndApproveAgain_KeepsOneRowPerClass_ClearsThePrimaryClass_AndMatchesMeAndTheScope()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.ConfirmEmail(Db, student.UserId);

        var approved = await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, student.UserId, Class9, Class7));
        Assert.Equal(SystemRoles.Student, approved.Role);
        Assert.Equal([Class7, Class9], approved.ClassIds);
        Db.Execute(
            "INSERT INTO identity.student_profiles (user_id, created_by_user_id, created_at, declared_class_id, primary_class_id) " +
            $"VALUES ('{student.UserId}', '{superAdmin.UserId}', now(), '{Class6}', '{Class9}')");
        var me = (await ReadAsync<MeResponse>(await _api.SendAsync(HttpMethod.Get, "/api/v1/me", student))).StudentClassAccess!;
        Assert.Equal((Class6, Class9), (me.DeclaredClassId, me.PrimaryClassId));
        Assert.Equal([Class7, Class9], me.ApprovedClassIds);

        // Revoking the primary class clears it in the same transaction; the row stays, revoked.
        await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, student.UserId, Class7));
        Assert.Equal(
            [$"{Class7}|Approved|", $"{Class9}|Revoked|{superAdmin.UserId}"],
            Db.Column($"SELECT class_id || '|' || status || '|' || coalesce(revoked_by::text, '') FROM identity.student_class_access WHERE student_user_id = '{student.UserId}' ORDER BY class_id"));
        Assert.Equal("", Db.Single($"SELECT coalesce(primary_class_id::text, '') FROM identity.student_profiles WHERE user_id = '{student.UserId}'"));
        var revoked = AuditsOf(student.UserId, "identity.student_class_access_changed")[1];
        Assert.Empty(revoked.Values("approved"));
        Assert.Equal([Class9.ToString()], revoked.Values("revoked"));
        Assert.True(revoked.Metadata.GetProperty("primaryClassCleared").GetBoolean());
        Assert.Equal([Class7], (await TestClassAccess.ScopeOfAsync(factory, student)).ClassIds);

        // Approved again: the same row is reused.
        await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, student.UserId, Class7, Class9));
        Assert.Equal("2", Db.Single($"SELECT count(*) FROM identity.student_class_access WHERE student_user_id = '{student.UserId}'"));
        Assert.Equal([Class7, Class9], (await ReadAsync<UserClassAccessResponse>(await _api.SendAsync(HttpMethod.Get, PathOf(student.UserId), superAdmin))).ClassIds);
        Assert.Equal([Class7, Class9], (await TestClassAccess.ScopeOfAsync(factory, student)).ClassIds.Order());
        me = (await ReadAsync<MeResponse>(await _api.SendAsync(HttpMethod.Get, "/api/v1/me", student))).StudentClassAccess!;
        Assert.Equal([Class7, Class9], me.ApprovedClassIds);
        Assert.Null(me.PrimaryClassId); // the primary class is not restored
        Assert.Equal(3, AuditsOf(student.UserId, "identity.student_class_access_changed").Count);
    }

    [Fact]
    public async Task SignIn_ForAStudent_ReturnsItsEffectiveClasses()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var account = await TestAccounts.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.Approve(Db, account.Id, superAdmin.UserId, Class8);
        using var client = factory.CreateBrowserClient();

        var me = await ReadAsync<MeResponse>(await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password));

        Assert.Equal([Class8], me.StudentClassAccess!.ApprovedClassIds);
        Assert.Equal(((Guid?)null, (Guid?)null), (me.StudentClassAccess.DeclaredClassId, me.StudentClassAccess.PrimaryClassId));
    }

    // ---- accounts that are not eligible (D-D) ------------------------------------------------------------------

    [Fact]
    public async Task IneligibleAccounts_CanHoldStoredAccess_ButGetNoClassScope()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var suspended = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        Db.Execute($"UPDATE identity.users SET status = 'Suspended', suspended_until = NULL WHERE id = '{suspended.UserId}'");
        var pending = await TestAccounts.CreateAsync(factory, SystemRoles.AcademicAdmin, password: null, emailConfirmed: false); // invitation not accepted
        var unverified = await TestSessions.CreateAsync(factory, SystemRoles.Student); // email not confirmed

        Assert.Equal([Class6], (await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, suspended.UserId, Class6))).ClassIds);
        Assert.Equal([Class6], (await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, pending.Id, Class6))).ClassIds);
        Assert.Equal([Class7], (await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, unverified.UserId, Class7))).ClassIds);

        await using var scope = factory.Services.CreateAsyncScope();
        var reads = scope.ServiceProvider.GetRequiredService<IClassAccessReadQueries>();
        Assert.Null(await reads.GetStaffAssignmentsAsync(suspended.UserId, SystemRoles.AcademicAdminId)); // stored, but no scope
        Assert.NotNull(await reads.GetStaffAssignmentsAsync(pending.Id, SystemRoles.AcademicAdminId)); // active: usable once signed in
        Assert.Same(ClassScope.None, await TestClassAccess.ScopeOfAsync(factory, unverified));
        var me = (await ReadAsync<MeResponse>(await _api.SendAsync(HttpMethod.Get, "/api/v1/me", unverified))).StudentClassAccess!;
        Assert.Empty(me.ApprovedClassIds); // effective classes only (D-C)
    }

    // ---- S4.4: effective classes and Student fields in the response (D-1, D-2) ----------------------------------

    [Fact]
    public async Task Response_HasExactlyTheContractFields_AndStudentIsNullForStaff()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var staff = await TestSessions.CreateAsync(factory, SystemRoles.Marketing);

        using var response = await PutAsync(superAdmin, staff.UserId, Class6);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());

        Assert.Equal(["classIds", "effectiveClassIds", "role", "student", "userId"], body.RootElement.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("student").ValueKind);
        Assert.Equal([Class6.ToString()], body.RootElement.GetProperty("effectiveClassIds").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task EffectiveClasses_FollowTheServerSideScope_ForEveryAccountState()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var staff = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, staff.UserId, Class6));

        foreach (var (state, effective) in new[]
        {
            ("status = 'Active', suspended_until = NULL", true),
            ("status = 'Suspended', suspended_until = NULL", false),
            ("status = 'Suspended', suspended_until = now() - interval '1 hour'", true),
            ("status = 'Blocked', suspended_until = NULL", false),
            ("status = 'Disabled', suspended_until = NULL", false),
        })
        {
            Db.Execute($"UPDATE identity.users SET {state} WHERE id = '{staff.UserId}'");
            var read = await ReadAsync<UserClassAccessResponse>(await _api.SendAsync(HttpMethod.Get, PathOf(staff.UserId), superAdmin));
            Assert.Equal([Class6], read.ClassIds); // stored, whatever the state (D-D)
            Assert.True(effective == (read.EffectiveClassIds.Count == 1), state);

            // The same answer as the class-access read query the real scope uses (S4.2).
            await using var scope = factory.Services.CreateAsyncScope();
            var reads = scope.ServiceProvider.GetRequiredService<IClassAccessReadQueries>();
            Assert.Equal(effective, await reads.GetStaffAssignmentsAsync(staff.UserId, SystemRoles.AcademicAdminId) is not null);
        }
    }

    [Fact]
    public async Task Student_EffectiveClassesNeedAConfirmedEmail_AndTheDeclaredAndPrimaryClassAreShownAsStored()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student); // email not confirmed

        var approved = await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, student.UserId, Class7, Class9));
        Assert.Equal([Class7, Class9], approved.ClassIds);
        Assert.Empty(approved.EffectiveClassIds);
        Assert.Equal(new StudentClassProfileResponse(null, null), approved.Student); // no profile yet

        Db.Execute(
            "INSERT INTO identity.student_profiles (user_id, created_by_user_id, created_at, declared_class_id, primary_class_id) " +
            $"VALUES ('{student.UserId}', '{superAdmin.UserId}', now(), '{Class6}', '{Class9}')");
        TestClassAccess.ConfirmEmail(Db, student.UserId);
        var read = await ReadAsync<UserClassAccessResponse>(await _api.SendAsync(HttpMethod.Get, PathOf(student.UserId), superAdmin));
        Assert.Equal([Class7, Class9], read.EffectiveClassIds);
        Assert.Equal(new StudentClassProfileResponse(Class6, Class9), read.Student);
        Assert.Equal([Class7, Class9], (await TestClassAccess.ScopeOfAsync(factory, student)).ClassIds.Order());

        // Revoking the primary class: the PUT answer already shows it cleared; the declared class is unchanged.
        var revoked = await ReadAsync<UserClassAccessResponse>(await PutAsync(superAdmin, student.UserId, Class7));
        Assert.Equal(new StudentClassProfileResponse(Class6, null), revoked.Student);
        Assert.Equal([Class7], revoked.EffectiveClassIds);
    }

    // ---- transactions and concurrency --------------------------------------------------------------------------

    [Fact]
    public async Task AFailedAuditWrite_RollsBackTheChange()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var target = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        Db.Execute("""
            CREATE FUNCTION public.test_fail_class_access_audit() RETURNS trigger LANGUAGE plpgsql AS
            $$ BEGIN IF NEW.action = 'identity.class_access_changed' THEN RAISE EXCEPTION 'test: audit write failed'; END IF; RETURN NEW; END $$;
            CREATE TRIGGER test_fail_class_access_audit BEFORE INSERT ON audit.audit_logs FOR EACH ROW EXECUTE FUNCTION public.test_fail_class_access_audit();
            """);
        try
        {
            using var response = await PutAsync(superAdmin, target.UserId, Class6);

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.DoesNotContain("audit write failed", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        finally
        {
            Db.Execute("DROP TRIGGER test_fail_class_access_audit ON audit.audit_logs; DROP FUNCTION public.test_fail_class_access_audit();");
        }

        Assert.Equal("0", Db.Single($"SELECT count(*) FROM identity.user_class_access WHERE user_id = '{target.UserId}'"));
    }

    [Fact]
    public async Task Put_WaitsForTheTargetsRowLock_ThenAppliesOnTopOfTheCommittedState()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var target = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);

        await using var blocker = new NpgsqlConnection(factory.PostgresConnectionString);
        await blocker.OpenAsync();
        await using var transaction = await blocker.BeginTransactionAsync();
        await using (var lockUser = new NpgsqlCommand($"SELECT id FROM identity.users WHERE id = '{target.UserId}' FOR UPDATE", blocker, transaction))
        {
            await lockUser.ExecuteScalarAsync();
        }

        await using (var grant = new NpgsqlCommand(
            "INSERT INTO identity.user_class_access (user_id, role_id, class_id, granted_by, granted_at) " +
            $"VALUES ('{target.UserId}', '{SystemRoles.AcademicAdminId}', '{Class8}', '{superAdmin.UserId}', now())", blocker, transaction))
        {
            await grant.ExecuteNonQueryAsync();
        }

        var waiting = PutAsync(superAdmin, target.UserId, Class6);
        await _api.WaitForLockWaiterAsync("FOR UPDATE", TimeSpan.FromSeconds(30));
        Assert.False(waiting.IsCompleted, "The update of a locked account must wait for the lock.");

        await transaction.CommitAsync();
        using var response = await waiting.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([Class6.ToString()], Db.Column($"SELECT class_id::text FROM identity.user_class_access WHERE user_id = '{target.UserId}'"));
        var audit = Assert.Single(AuditsOf(target.UserId));
        Assert.Equal([Class6.ToString()], audit.Values("added"));
        Assert.Equal([Class8.ToString()], audit.Values("removed")); // it read the committed row
    }

    [Fact]
    public async Task ConcurrentUpdates_OfOneAccount_AllSucceed_AndTheAuditReplaysExactlyToTheFinalState()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var target = await TestSessions.CreateAsync(factory, SystemRoles.Marketing);
        Guid[][] sets = [[Class6], [Class6, Class7], [], [Class9, Class8], [Class7, Class9]];

        var responses = await Task.WhenAll(sets.Select(set => Task.Run(() => PutAsync(superAdmin, target.UserId, set))));

        for (var i = 0; i < sets.Length; i++)
        {
            using var response = responses[i];
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadFromJsonAsync<UserClassAccessResponse>(Json);
            Assert.Equal(sets[i].Order(), body!.ClassIds.Order()); // each response shows the set it committed
        }

        var replayed = new HashSet<string>();
        foreach (var audit in AuditsOf(target.UserId))
        {
            Assert.All(audit.Values("added"), added => Assert.True(replayed.Add(added), "added a stored class"));
            Assert.All(audit.Values("removed"), removed => Assert.True(replayed.Remove(removed), "removed a missing class"));
        }

        Assert.Equal(
            Db.Column($"SELECT class_id::text FROM identity.user_class_access WHERE user_id = '{target.UserId}'").Order(),
            replayed.Order());
    }

    // ---- helpers -----------------------------------------------------------------------------------------------

    private static string Detail(string problemJson)
    {
        using var body = JsonDocument.Parse(problemJson);
        return body.RootElement.GetProperty("detail").GetString()!;
    }

    private List<AuditRow> AuditsOf(Guid userId, string action = "identity.class_access_changed") =>
        Db.Rows(
            "SELECT action, outcome, actor_user_id::text, actor_role, entity_type, changes::text, metadata::text, xmin::text " +
            $"FROM audit.audit_logs WHERE action = '{action}' AND entity_id = '{userId}' ORDER BY occurred_at, id")
            .Select(row => new AuditRow(row[0], row[1], row[2], row[3], row[4], JsonDocument.Parse(row[5]).RootElement.Clone(), JsonDocument.Parse(row[6]).RootElement.Clone(), row[7]))
            .ToList();

    private sealed record AuditRow(
        string Action, string Outcome, string ActorUserId, string ActorRole, string EntityType, JsonElement Changes, JsonElement Metadata, string TransactionId)
    {
        public string[] Values(string name) => Changes.GetProperty(name).EnumerateArray().Select(value => value.GetString()!).ToArray();
    }
}

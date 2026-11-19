using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container: these tests change the role mappings of the whole database.</summary>
public sealed class RolePermissionManagementApiFactory : AuthApiFactory;

/// <summary>
/// S2.1c: <c>GET /roles</c>, <c>GET /permissions</c> and <c>PUT /roles/{id}/permissions</c> against a disposable
/// database: SuperAdmin-only access (N4) also for roles holding every delegable permission, the catalog and role
/// contents, full-set replacement (N3), validation and the R3 errors in both languages, the no-change rule (R4),
/// the audit event in the same transaction (N5), row-lock serialization, and CSRF/Origin. Every test starts from
/// empty mappings.
/// </summary>
public sealed class RolePermissionManagementTests(RolePermissionManagementApiFactory factory)
    : IClassFixture<RolePermissionManagementApiFactory>
{
    private const string RolesPath = "/api/v1/roles";
    private const string PermissionsPath = "/api/v1/permissions";
    private const string UsersPath = "/api/v1/users"; // requires users.read
    private const string AuditAction = "identity.role_permissions_changed";

    private static readonly string[] Delegable = Permissions.Catalog.Where(e => e.IsDelegable).Select(e => e.Code).ToArray();

    // OB-59: the codes each editable role may receive (users.read, users.manage-status, academic.* for AcademicAdmin;
    // marketing.manage for Marketing).
    private static readonly string[] AcademicAdminDelegable =
        Permissions.Catalog.Where(e => e.IsDelegableTo(SystemRoles.AcademicAdminId)).Select(e => e.Code).ToArray();

    private static readonly string[] MarketingDelegable =
        Permissions.Catalog.Where(e => e.IsDelegableTo(SystemRoles.MarketingId)).Select(e => e.Code).ToArray();
    private static readonly string[] SuperAdminOnly = Permissions.Catalog.Where(e => !e.IsDelegable).Select(e => e.Code).ToArray();

    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    // ---- Authorization -----------------------------------------------------------------------------------------

    [Fact]
    public async Task EveryEndpoint_WithoutASession_Is401()
    {
        Reset();

        await AssertProblemAsync(await GetAsync(RolesPath, caller: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await AssertProblemAsync(await GetAsync(PermissionsPath, caller: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await AssertProblemAsync(await PutAsync(caller: null, SystemRoles.MarketingId, [Permissions.UsersRead]), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        AssertNoMappingsAndNoAudit();
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    public async Task EveryEndpoint_ForAnyRoleButSuperAdmin_Is403_EvenWithEveryDelegablePermission(string role)
    {
        Reset();
        foreach (var code in AcademicAdminDelegable)
        {
            Grant(SystemRoles.AcademicAdminId, code);
        }

        foreach (var code in MarketingDelegable)
        {
            Grant(SystemRoles.MarketingId, code);
        }

        var caller = await TestSessions.CreateAsync(factory, role);
        var before = MappingRows();

        await AssertProblemAsync(await GetAsync(RolesPath, caller), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(await GetAsync(PermissionsPath, caller), HttpStatusCode.Forbidden, "auth.forbidden");

        // No self-granting and no escalation: neither the caller's own role nor the other editable role, neither a
        // SuperAdmin-only permission nor a removal.
        foreach (var target in RolePermission.AssignableRoleIds)
        {
            await AssertProblemAsync(await PutAsync(caller, target, [.. Delegable, Permissions.RolesManage]), HttpStatusCode.Forbidden, "auth.forbidden");
            await AssertProblemAsync(await PutAsync(caller, target, []), HttpStatusCode.Forbidden, "auth.forbidden");
        }

        Assert.Equal(before, MappingRows());
        Assert.Equal("0", AuditCount());
    }

    // ---- Reads -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Permissions_ListsTheCatalog_InCatalogOrder_WithoutDescriptions()
    {
        var admin = await TestSessions.CreateAsync(factory);

        using var response = await GetAsync(PermissionsPath, admin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var json = await response.Content.ReadAsStringAsync();
        var body = JsonSerializer.Deserialize<PermissionResponse[]>(json, JsonOptions)!;
        Assert.Equal(
            Permissions.Catalog.Select(e => (e.Id, e.Code, e.Group, e.IsDelegable)),
            body.Select(p => (p.Id, p.Code, p.Group, p.IsDelegable)));

        // OB-59: the roles each permission may be granted to, by stable role name, in fixed role order.
        Assert.Equal(
            Permissions.Catalog.Select(e => string.Join(",", e.DelegableTo.Select(id => SystemRoles.All.Single(role => role.Id == id).Name))),
            body.Select(p => string.Join(",", p.DelegableTo)));
        Assert.Equal([SystemRoles.AcademicAdmin], body.Single(p => p.Code == Permissions.AcademicManage).DelegableTo);
        Assert.Equal([SystemRoles.Marketing], body.Single(p => p.Code == Permissions.MarketingManage).DelegableTo);
        Assert.Empty(body.Single(p => p.Code == Permissions.AuditRead).DelegableTo);
        Assert.DoesNotContain("description", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Roles_ListsTheFourRoles_WithWhatEachHoldsNow()
    {
        Reset();
        Grant(SystemRoles.MarketingId, Permissions.MarketingManage);
        var admin = await TestSessions.CreateAsync(factory);

        using var response = await GetAsync(RolesPath, admin);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var body = (await response.Content.ReadFromJsonAsync<RoleResponse[]>(JsonOptions))!;
        Assert.Equal(
            [
                (SystemRoles.SuperAdminId, SystemRoles.SuperAdmin, false, string.Join(",", Permissions.All)),
                (SystemRoles.AcademicAdminId, SystemRoles.AcademicAdmin, true, ""),
                (SystemRoles.MarketingId, SystemRoles.Marketing, true, Permissions.MarketingManage),
                (SystemRoles.StudentId, SystemRoles.Student, false, ""),
            ],
            body.Select(r => (r.Id, r.Name, r.IsEditable, string.Join(",", r.Permissions))));
    }

    // ---- Updates -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Put_ReplacesTheSet_AuditsAddedAndRemoved_InTheSameTransaction_AndAppliesOnTheNextRequest()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var academic = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(UsersPath, academic)).StatusCode);

        // 1. Grant two (requested out of order; the response is in catalog order).
        using (var response = await PutAsync(admin, SystemRoles.AcademicAdminId, [Permissions.AcademicManage, Permissions.UsersRead]))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
            var body = (await response.Content.ReadFromJsonAsync<RoleResponse>(JsonOptions))!;
            Assert.Equal((SystemRoles.AcademicAdminId, SystemRoles.AcademicAdmin, true), (body.Id, body.Name, body.IsEditable));
            Assert.Equal([Permissions.UsersRead, Permissions.AcademicManage], body.Permissions);
        }

        Assert.Equal([Permissions.UsersRead, Permissions.AcademicManage], StoredCodes(SystemRoles.AcademicAdminId));
        Assert.Empty(StoredCodes(SystemRoles.MarketingId));
        var first = Audits().Single();
        Assert.Equal(
            ["Success", admin.UserId.ToString(), SystemRoles.SuperAdmin, "role", SystemRoles.AcademicAdminId.ToString()],
            first.Columns);
        AssertDiff(first, new[] { Permissions.UsersRead, Permissions.AcademicManage }, Array.Empty<string>());
        Assert.Equal(["added", "removed"], first.ChangeKeys);
        using (var metadata = JsonDocument.Parse(first.Metadata))
        {
            // The role name, plus the trace id every audit event carries; nothing else.
            Assert.Equal(["role", "traceId"], metadata.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.Equal(SystemRoles.AcademicAdmin, metadata.RootElement.GetProperty("role").GetString());
        }

        // Atomic: the mappings and the audit row were written by the same database transaction.
        Assert.Equal([first.TransactionId], _db.Column($"SELECT DISTINCT xmin::text FROM identity.role_permissions WHERE role_id = '{SystemRoles.AcademicAdminId}'"));

        // The grant applies on the AcademicAdmin session's next request.
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(UsersPath, academic)).StatusCode);

        // 2. Replace with a different set.
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(admin, SystemRoles.AcademicAdminId, [Permissions.UsersManageStatus])).StatusCode);
        Assert.Equal([Permissions.UsersManageStatus], StoredCodes(SystemRoles.AcademicAdminId));
        var second = Audits()[1];
        AssertDiff(second, new[] { Permissions.UsersManageStatus }, new[] { Permissions.UsersRead, Permissions.AcademicManage });
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(UsersPath, academic)).StatusCode);

        // 3. An empty list removes everything.
        using (var response = await PutAsync(admin, SystemRoles.AcademicAdminId, []))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Empty((await response.Content.ReadFromJsonAsync<RoleResponse>(JsonOptions))!.Permissions);
        }

        Assert.Empty(StoredCodes(SystemRoles.AcademicAdminId));
        var third = Audits()[2];
        AssertDiff(third, Array.Empty<string>(), new[] { Permissions.UsersManageStatus });
        Assert.Equal(3, Audits().Count);
    }

    [Fact]
    public async Task Put_ForAcademicAdmin_LeavesMarketingUntouched()
    {
        Reset();
        Grant(SystemRoles.MarketingId, Permissions.MarketingManage);
        var admin = await TestSessions.CreateAsync(factory);

        Assert.Equal(HttpStatusCode.OK, (await PutAsync(admin, SystemRoles.AcademicAdminId, [.. AcademicAdminDelegable])).StatusCode);

        Assert.Equal(AcademicAdminDelegable, StoredCodes(SystemRoles.AcademicAdminId));
        Assert.Equal([Permissions.MarketingManage], StoredCodes(SystemRoles.MarketingId));
        Assert.Equal(SystemRoles.AcademicAdminId.ToString(), Assert.Single(Audits()).Columns[4]);
    }

    [Fact]
    public async Task Put_WithNoChange_Returns200WithTheCurrentSet_WritesNothing_AndAuditsNothing()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(admin, SystemRoles.AcademicAdminId, [Permissions.UsersRead, Permissions.AcademicManage])).StatusCode);
        var rowsBefore = MappingRows();
        Assert.Single(Audits());

        // The same set in another order is no change (R4).
        factory.Commands.Reset();
        using var response = await PutAsync(admin, SystemRoles.AcademicAdminId, [Permissions.AcademicManage, Permissions.UsersRead]);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([Permissions.UsersRead, Permissions.AcademicManage], (await response.Content.ReadFromJsonAsync<RoleResponse>(JsonOptions))!.Permissions);
        Assert.Single(Audits());
        Assert.Equal(rowsBefore, MappingRows()); // same rows, same xmin: nothing was deleted, inserted or rewritten
        Assert.DoesNotContain(factory.Commands.Commands, command =>
            command.TrimStart().StartsWith("INSERT", StringComparison.OrdinalIgnoreCase)
            || command.TrimStart().StartsWith("DELETE", StringComparison.OrdinalIgnoreCase)
            || command.TrimStart().StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase));

        // An empty set on empty mappings is no change either.
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(admin, SystemRoles.MarketingId, [])).StatusCode);
        Assert.Single(Audits());
    }

    // ---- Validation and errors ---------------------------------------------------------------------------------

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"permissions":null}""")]
    [InlineData("""{"permissions":["users.unknown"]}""")]
    [InlineData("""{"permissions":["USERS.READ"]}""")]
    [InlineData("""{"permissions":[" users.read"]}""")]
    [InlineData("""{"permissions":["users.read","users.read"]}""")]
    [InlineData("""{"permissions":[""]}""")]
    [InlineData("""{"permissions":[null]}""")]
    [InlineData("""{"permissions":["users.read","users.read","users.read","users.read","users.read","users.read","users.read","users.read","users.read"]}""")]
    [InlineData("""{"permissions":"users.read"}""")]
    [InlineData("""{"permissions":[1]}""")]
    public async Task Put_WithAnInvalidBody_Is400ValidationFailed_AndChangesNothing(string json)
    {
        Reset();
        Grant(SystemRoles.MarketingId, Permissions.MarketingManage);
        var admin = await TestSessions.CreateAsync(factory);
        var before = MappingRows();

        using var response = await PutRawAsync(admin, SystemRoles.MarketingId, json);

        var body = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation.failed");
        Assert.DoesNotContain("users.unknown", body, StringComparison.Ordinal);
        Assert.Equal(before, MappingRows());
        Assert.Equal("0", AuditCount());
    }

    public static TheoryData<string, string, string[], HttpStatusCode, string> Refusals()
    {
        var data = new TheoryData<string, string, string[], HttpStatusCode, string>();
        foreach (var language in new[] { "en", "bn" })
        {
            data.Add(language, Guid.NewGuid().ToString(), [Permissions.UsersRead], HttpStatusCode.NotFound, "identity.role.not_found");
            data.Add(language, SystemRoles.SuperAdminId.ToString(), [], HttpStatusCode.UnprocessableEntity, "identity.role.superadmin_protected");
            data.Add(language, SystemRoles.SuperAdminId.ToString(), [Permissions.UsersRead], HttpStatusCode.UnprocessableEntity, "identity.role.superadmin_protected");
            data.Add(language, SystemRoles.StudentId.ToString(), [Permissions.UsersRead], HttpStatusCode.UnprocessableEntity, "identity.role.not_editable");
            data.Add(language, SystemRoles.StudentId.ToString(), [], HttpStatusCode.UnprocessableEntity, "identity.role.not_editable");
            foreach (var code in SuperAdminOnly)
            {
                data.Add(language, SystemRoles.MarketingId.ToString(), [code], HttpStatusCode.UnprocessableEntity, "identity.role.permission_not_delegable");
            }

            // Mixed with delegable codes: nothing at all is applied.
            data.Add(language, SystemRoles.AcademicAdminId.ToString(), [Permissions.UsersRead, Permissions.AuditRead], HttpStatusCode.UnprocessableEntity, "identity.role.permission_not_delegable");
            data.Add(language, SystemRoles.AcademicAdminId.ToString(), [.. Delegable, Permissions.RolesManage], HttpStatusCode.UnprocessableEntity, "identity.role.permission_not_delegable");

            // OB-59: delegable, but not to this role (alone, or mixed with codes the role may hold).
            foreach (var code in AcademicAdminDelegable)
            {
                data.Add(language, SystemRoles.MarketingId.ToString(), [code], HttpStatusCode.UnprocessableEntity, "identity.role.permission_not_delegable_to_role");
            }

            data.Add(language, SystemRoles.MarketingId.ToString(), [Permissions.MarketingManage, Permissions.AcademicManage], HttpStatusCode.UnprocessableEntity, "identity.role.permission_not_delegable_to_role");
            data.Add(language, SystemRoles.AcademicAdminId.ToString(), [Permissions.MarketingManage], HttpStatusCode.UnprocessableEntity, "identity.role.permission_not_delegable_to_role");
            data.Add(language, SystemRoles.AcademicAdminId.ToString(), [Permissions.UsersRead, Permissions.MarketingManage], HttpStatusCode.UnprocessableEntity, "identity.role.permission_not_delegable_to_role");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task Put_Refusals_AreLocalizedProblems_AndChangeNothing(string language, string roleId, string[] codes, HttpStatusCode status, string code)
    {
        Reset();
        Grant(SystemRoles.MarketingId, Permissions.MarketingManage);
        var admin = await TestSessions.CreateAsync(factory);
        var before = MappingRows();

        using var response = await PutAsync(admin, Guid.Parse(roleId), codes, language);

        using var body = JsonDocument.Parse(await AssertProblemAsync(response, status, code));
        Assert.Equal(ExpectedTitles[(code, language)], body.RootElement.GetProperty("title").GetString());
        Assert.False(string.IsNullOrWhiteSpace(body.RootElement.GetProperty("detail").GetString()));
        Assert.Equal(before, MappingRows());
        Assert.Equal("0", AuditCount());
    }

    [Theory]
    [InlineData("en")]
    [InlineData("bn")]
    public async Task Put_ManageClassAccess_ForAcademicAdmin_IsRefused_AloneOrAmongItsOwnCodes_AndOnlySuperAdminHoldsIt(string language)
    {
        // S4.1b (S4-D2, OB-2, OB-59): users.manage-class-access is SuperAdmin-only. (Marketing is covered by Refusals.)
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var before = MappingRows();

        foreach (var codes in new string[][] { [Permissions.UsersManageClassAccess], [.. AcademicAdminDelegable, Permissions.UsersManageClassAccess] })
        {
            using var response = await PutAsync(admin, SystemRoles.AcademicAdminId, codes, language);

            using var problem = JsonDocument.Parse(
                await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "identity.role.permission_not_delegable"));
            Assert.Equal(ExpectedTitles[("identity.role.permission_not_delegable", language)], problem.RootElement.GetProperty("title").GetString());
        }

        Assert.Equal(before, MappingRows());
        Assert.Equal("0", AuditCount());
        using var rolesResponse = await GetAsync(RolesPath, admin);
        var roles = (await rolesResponse.Content.ReadFromJsonAsync<RoleResponse[]>(JsonOptions))!;
        Assert.Equal(
            [SystemRoles.SuperAdmin],
            roles.Where(role => role.Permissions.Contains(Permissions.UsersManageClassAccess)).Select(role => role.Name));
    }

    // ---- Atomicity ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Put_WhenTheAuditWriteFails_ChangesNothing()
    {
        Reset();
        Grant(SystemRoles.MarketingId, Permissions.MarketingManage);
        var admin = await TestSessions.CreateAsync(factory);
        var before = MappingRows();

        // Only for this test: the audit insert of this action fails inside the update's transaction.
        _db.Execute("""
            CREATE FUNCTION public.test_fail_role_audit() RETURNS trigger LANGUAGE plpgsql AS
            $$ BEGIN IF NEW.action = 'identity.role_permissions_changed' THEN RAISE EXCEPTION 'test: audit write failed'; END IF; RETURN NEW; END $$;
            CREATE TRIGGER test_fail_role_audit BEFORE INSERT ON audit.audit_logs FOR EACH ROW EXECUTE FUNCTION public.test_fail_role_audit();
            """);
        try
        {
            using var response = await PutAsync(admin, SystemRoles.AcademicAdminId, [Permissions.UsersRead, Permissions.UsersManageStatus]);

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.DoesNotContain("audit write failed", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        finally
        {
            _db.Execute("DROP TRIGGER test_fail_role_audit ON audit.audit_logs; DROP FUNCTION public.test_fail_role_audit();");
        }

        Assert.Equal(before, MappingRows());
        Assert.Equal("0", AuditCount());

        // Without the failure the same request succeeds.
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(admin, SystemRoles.AcademicAdminId, [Permissions.UsersRead, Permissions.UsersManageStatus])).StatusCode);
        Assert.Equal([Permissions.UsersRead, Permissions.UsersManageStatus], StoredCodes(SystemRoles.AcademicAdminId));
    }

    // ---- Concurrency -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Put_WaitsForTheRoleLock_ThenAppliesOnTopOfTheCommittedState_WhileOtherRolesAreNotBlocked()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);

        await using var blocker = new NpgsqlConnection(factory.PostgresConnectionString);
        await blocker.OpenAsync();
        await using var transaction = await blocker.BeginTransactionAsync();
        await using (var lockRole = new NpgsqlCommand($"SELECT id FROM identity.roles WHERE id = '{SystemRoles.AcademicAdminId}' FOR UPDATE", blocker, transaction))
        {
            await lockRole.ExecuteScalarAsync();
        }

        // Another writer holding the AcademicAdmin role lock grants users.read but has not committed yet.
        await using (var grant = new NpgsqlCommand($"INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{SystemRoles.AcademicAdminId}', '{PermissionId(Permissions.UsersRead)}')", blocker, transaction))
        {
            await grant.ExecuteNonQueryAsync();
        }

        var waiting = PutAsync(admin, SystemRoles.AcademicAdminId, [Permissions.AcademicManage]);

        // A different role has its own lock and is not blocked.
        using (var other = await PutAsync(admin, SystemRoles.MarketingId, [Permissions.MarketingManage]).WaitAsync(TimeSpan.FromSeconds(30)))
        {
            Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        }

        await Task.Delay(TimeSpan.FromSeconds(1.5));
        Assert.False(waiting.IsCompleted, "The update of a locked role must wait for the lock.");

        await transaction.CommitAsync();
        using var response = await waiting.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([Permissions.AcademicManage], StoredCodes(SystemRoles.AcademicAdminId));

        // It read the state committed while it waited: users.read is reported as removed.
        var audit = Audits().Single(a => a.Columns[4] == SystemRoles.AcademicAdminId.ToString());
        AssertDiff(audit, new[] { Permissions.AcademicManage }, new[] { Permissions.UsersRead });
    }

    [Fact]
    public async Task ConcurrentUpdates_OfOneRole_AllSucceed_AndTheAuditReplaysExactlyToTheFinalState()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        string[][] sets =
        [
            [Permissions.UsersRead],
            [Permissions.UsersRead, Permissions.AcademicManage],
            [],
            [Permissions.UsersManageStatus],
            [.. AcademicAdminDelegable],
            [Permissions.AcademicPublish],
            [Permissions.UsersRead, Permissions.UsersManageStatus],
            [Permissions.AcademicManage],
        ];

        var responses = await Task.WhenAll(sets.Select(set => Task.Run(() => PutAsync(admin, SystemRoles.AcademicAdminId, set))));

        for (var i = 0; i < sets.Length; i++)
        {
            Assert.Equal(HttpStatusCode.OK, responses[i].StatusCode);

            // Each response shows the set that request committed, in catalog order, never another request's set.
            var expected = Permissions.All.Where(sets[i].Contains).ToArray();
            Assert.Equal(expected, (await responses[i].Content.ReadFromJsonAsync<RoleResponse>(JsonOptions))!.Permissions);
            responses[i].Dispose();
        }

        // Serialized: every audited change saw the result of the one before it.
        var state = new HashSet<string>(StringComparer.Ordinal);
        foreach (var audit in Audits())
        {
            Assert.All(audit.Removed, code => Assert.Contains(code, state));
            Assert.All(audit.Added, code => Assert.DoesNotContain(code, state));
            Assert.NotEmpty(audit.Added.Concat(audit.Removed));
            state.ExceptWith(audit.Removed);
            state.UnionWith(audit.Added);
        }

        Assert.Equal(Permissions.All.Where(state.Contains), StoredCodes(SystemRoles.AcademicAdminId));
    }

    // ---- CSRF and Origin ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Put_WithoutACsrfToken_WithAForeignOrigin_OrWithoutAnOrigin_Is403_AndChangesNothing()
    {
        Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var path = $"{RolesPath}/{SystemRoles.AcademicAdminId}/permissions";
        using var client = factory.CreateClient(new() { BaseAddress = TestFrontend.BaseAddress });
        var payload = new UpdateRolePermissionsRequest([Permissions.UsersRead]);

        using (var noCsrf = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(payload) })
        {
            noCsrf.Headers.Add("Origin", TestFrontend.Origin);
            noCsrf.Headers.Add("Cookie", admin.Cookie);
            await AssertProblemAsync(await client.SendAsync(noCsrf), HttpStatusCode.Forbidden, "auth.csrf_invalid");
        }

        var csrf = await TestFrontend.FetchCsrfAsync(client, admin.Cookie);
        using (var foreign = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(payload) })
        {
            foreign.Headers.Add("Origin", "https://evil.example");
            foreign.Headers.Add("Cookie", $"{admin.Cookie}; {csrf.Cookie}");
            foreign.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
            await AssertProblemAsync(await client.SendAsync(foreign), HttpStatusCode.Forbidden, "auth.origin_invalid");
        }

        using (var noOrigin = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(payload) })
        {
            noOrigin.Headers.Add("Cookie", $"{admin.Cookie}; {csrf.Cookie}");
            noOrigin.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
            await AssertProblemAsync(await client.SendAsync(noOrigin), HttpStatusCode.Forbidden, "auth.origin_invalid");
        }

        AssertNoMappingsAndNoAudit();

        // The same request with Origin and CSRF token is accepted.
        using (var valid = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(payload) })
        {
            valid.Headers.Add("Origin", TestFrontend.Origin);
            valid.Headers.Add("Cookie", $"{admin.Cookie}; {csrf.Cookie}");
            valid.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(valid)).StatusCode);
        }

        Assert.Equal([Permissions.UsersRead], StoredCodes(SystemRoles.AcademicAdminId));
    }

    // ---- Helpers -----------------------------------------------------------------------------------------------

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly Dictionary<(string Code, string Language), string> ExpectedTitles = new()
    {
        [("identity.role.not_found", "en")] = "Role not found",
        [("identity.role.not_found", "bn")] = "ভূমিকা পাওয়া যায়নি",
        [("identity.role.superadmin_protected", "en")] = "Not allowed",
        [("identity.role.superadmin_protected", "bn")] = "অনুমতি নেই",
        [("identity.role.not_editable", "en")] = "Not allowed",
        [("identity.role.not_editable", "bn")] = "অনুমতি নেই",
        [("identity.role.permission_not_delegable", "en")] = "Not allowed",
        [("identity.role.permission_not_delegable", "bn")] = "অনুমতি নেই",
        [("identity.role.permission_not_delegable_to_role", "en")] = "Not allowed",
        [("identity.role.permission_not_delegable_to_role", "bn")] = "অনুমতি নেই",
    };

    private sealed record AuditRow(string[] Columns, string[] Added, string[] Removed, string[] ChangeKeys, string Metadata, string TransactionId);

    /// <summary>Empty mappings; audit rows written before this point are ignored (the audit table is append-only).</summary>
    private void Reset()
    {
        _db.Execute("DELETE FROM identity.role_permissions");
        AuditFloor = _db.Single("SELECT coalesce(max(occurred_at), '-infinity')::text FROM audit.audit_logs");
    }

    /// <summary>Audit rows of this action written after the last <see cref="Reset"/> (the audit table is append-only).</summary>
    private string AuditFloor { get; set; } = "-infinity";

    private string AuditCount() =>
        _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action = '{AuditAction}' AND occurred_at > '{AuditFloor}'");

    private List<AuditRow> Audits() =>
        _db.Rows($"SELECT outcome, actor_user_id::text, actor_role, entity_type, entity_id, changes::text, metadata::text, xmin::text FROM audit.audit_logs WHERE action = '{AuditAction}' AND occurred_at > '{AuditFloor}' ORDER BY occurred_at, id")
            .Select(row =>
            {
                using var changes = JsonDocument.Parse(row[5]);
                string[] Codes(string name) => changes.RootElement.GetProperty(name).EnumerateArray().Select(e => e.GetString()!).ToArray();
                return new AuditRow(row[..5], Codes("added"), Codes("removed"), changes.RootElement.EnumerateObject().Select(p => p.Name).ToArray(), row[6], row[7]);
            })
            .ToList();

    private static void AssertDiff(AuditRow audit, string[] added, string[] removed)
    {
        Assert.Equal(added, audit.Added);
        Assert.Equal(removed, audit.Removed);
    }

    private void AssertNoMappingsAndNoAudit()
    {
        Assert.Equal("0", _db.Single("SELECT count(*) FROM identity.role_permissions"));
        Assert.Equal("0", AuditCount());
    }

    private List<string> StoredCodes(Guid roleId) =>
        _db.Column($"SELECT p.code FROM identity.role_permissions m JOIN identity.permissions p ON p.id = m.permission_id WHERE m.role_id = '{roleId}' ORDER BY p.id");

    /// <summary>Every mapping row with its creating transaction, so a rewrite would be visible.</summary>
    private List<string> MappingRows() =>
        _db.Column("SELECT role_id::text || '/' || permission_id::text || '/' || xmin::text FROM identity.role_permissions ORDER BY role_id, permission_id");

    private void Grant(Guid roleId, string code) =>
        _db.Execute($"INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{roleId}', '{PermissionId(code)}')");

    private static Guid PermissionId(string code) => Permissions.Catalog.Single(entry => entry.Code == code).Id;

    private static async Task<string> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var json = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"Expected {status}, got {response.StatusCode}: {json}");
        using var body = JsonDocument.Parse(json);
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
        response.Dispose();
        return json;
    }

    private async Task<HttpResponseMessage> GetAsync(string path, TestSessions.SignedIn? caller)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (caller is not null)
        {
            request.Headers.Add("Cookie", caller.Cookie);
        }

        return await client.SendAsync(request);
    }

    private Task<HttpResponseMessage> PutAsync(TestSessions.SignedIn? caller, Guid roleId, string[] codes, string language = "en") =>
        PutRawAsync(caller, roleId, JsonSerializer.Serialize(new UpdateRolePermissionsRequest(codes), JsonOptions), language);

    private async Task<HttpResponseMessage> PutRawAsync(TestSessions.SignedIn? caller, Guid roleId, string json, string language = "en")
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Put, $"{RolesPath}/{roleId}/permissions")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Accept-Language", language);
        if (caller is not null)
        {
            request.Headers.Add("Cookie", caller.Cookie);
        }

        return await client.SendAsync(request);
    }
}

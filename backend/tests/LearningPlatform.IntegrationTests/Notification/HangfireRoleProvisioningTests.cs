using LearningPlatform.IntegrationTests.Infrastructure;

namespace LearningPlatform.IntegrationTests.Notification;

/// <summary>
/// G1 S4b-1 review finding L4: the role provisioning (<c>database/scripts/roles/provision-g1-s4b-roles.sql</c>) fails
/// closed. On any state outside the role model (memberships, ADMIN or INHERIT options, privileges on the hangfire schema
/// or its objects, default privileges, role attributes, ownership) it refuses before changing anything and names the
/// deviation; on a clean database it creates exactly the role model, and a re-run changes nothing. Role memberships are
/// cluster-wide, so every test gets its own disposable container (xUnit creates a new instance per test).
/// </summary>
public sealed class HangfireRoleProvisioningTests : IAsyncLifetime
{
    private const string Database = "hangfire_installer_tests";
    private readonly HangfireInstallerPostgres _postgres = new();

    public Task InitializeAsync() => _postgres.InitializeAsync();

    public Task DisposeAsync() => _postgres.DisposeAsync();

    private TestDatabase Db => new(HangfireScripts.ForDatabase(_postgres.SuperuserConnectionString, Database));

    [Fact]
    public async Task ACleanDatabase_GetsExactlyTheRoleModel_AndReRunsChangeNothing()
    {
        var first = await RolesAsync();
        Assert.True(first.ExitCode == 0, first.Stderr);

        Assert.Equal(["lp_schema_owner|lp_migrator|admin=false|inherit=false|set=true"], Memberships());
        Assert.Equal(
            ["lp_api|login=true|privileged=false", "lp_migrator|login=true|privileged=false", "lp_schema_owner|login=false|privileged=false", "lp_worker|login=true|privileged=false"],
            Db.Column("""
                SELECT rolname || '|login=' || rolcanlogin || '|privileged=' || (rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls)
                  FROM pg_roles WHERE rolname LIKE 'lp\_%'
                """).Order(StringComparer.Ordinal));
        Assert.Equal(
            new[] { "hangfire|r|lp_worker|DELETE", "hangfire|r|lp_worker|INSERT", "hangfire|r|lp_worker|SELECT", "hangfire|r|lp_worker|UPDATE", "hangfire|S|lp_worker|USAGE" }.Order(StringComparer.Ordinal),
            DefaultPrivileges().Order(StringComparer.Ordinal));
        Assert.Equal(["lp_worker|USAGE"], SchemaPrivileges());

        // A re-run, then the installer, then another re-run: still exactly the role model; the version table stays SELECT-only.
        var before = State();
        Assert.Equal(0, (await RolesAsync()).ExitCode);
        Assert.Equal(before, State());
        var install = await _postgres.PsqlAsync(Database, "lp_migrator", HangfireScripts.Installer);
        Assert.True(install.ExitCode == 0, install.Stderr);
        var installed = State();
        var again = await RolesAsync();
        Assert.True(again.ExitCode == 0, again.Stderr);
        Assert.Equal(installed, State());
        Assert.Equal("False", Db.Single("SELECT has_table_privilege('lp_worker', 'hangfire.\"schema\"', 'UPDATE')"));
        Assert.Equal("True", Db.Single("SELECT has_table_privilege('lp_worker', 'hangfire.job', 'UPDATE')"));
    }

    public static TheoryData<string, string, string, string> Deviations => new()
    {
        // name, stage before the change (none | provisioned | installed), change (as superuser), expected fragment
        { "privileged predefined role", "none", "CREATE ROLE lp_worker LOGIN; GRANT pg_write_all_data TO lp_worker", "membership: lp_worker is a member of pg_write_all_data" },
        { "admin option", "provisioned", "GRANT lp_schema_owner TO lp_migrator WITH ADMIN TRUE", "lp_migrator is a member of lp_schema_owner (admin true" },
        { "inherit option", "provisioned", "GRANT lp_schema_owner TO lp_migrator WITH INHERIT TRUE", "inherit true" },
        { "another member of a managed role", "provisioned", "CREATE ROLE intruder; GRANT lp_worker TO intruder", "membership: intruder is a member of lp_worker" },
        { "api member of the owner", "provisioned", "GRANT lp_schema_owner TO lp_api", "membership: lp_api is a member of lp_schema_owner" },
        { "privileged attribute", "provisioned", "ALTER ROLE lp_api CREATEDB", "role lp_api has a privileged attribute" },
        { "owner can log in", "provisioned", "ALTER ROLE lp_schema_owner LOGIN", "role lp_schema_owner can log in" },
        { "schema owned by another role", "none", "CREATE SCHEMA hangfire", "schema hangfire is owned by postgres, not lp_schema_owner" },
        { "api schema usage", "provisioned", "GRANT USAGE ON SCHEMA hangfire TO lp_api", "schema hangfire: lp_api has USAGE" },
        { "public schema create", "provisioned", "GRANT CREATE ON SCHEMA hangfire TO PUBLIC", "schema hangfire: PUBLIC has CREATE" },
        { "api reads a table", "installed", "GRANT SELECT ON hangfire.job TO lp_api", "hangfire.job: lp_api has SELECT" },
        { "public reads a table", "installed", "GRANT SELECT ON hangfire.job TO PUBLIC", "hangfire.job: PUBLIC has SELECT" },
        { "worker writes the version table", "installed", "GRANT UPDATE ON hangfire.\"schema\" TO lp_worker", "lp_worker has UPDATE" },
        { "worker grant option", "installed", "GRANT SELECT ON hangfire.job TO lp_worker WITH GRANT OPTION", "hangfire.job: lp_worker has SELECT WITH GRANT OPTION" },
        { "object owned by another role", "installed", "CREATE TABLE hangfire.unrelated (id int)", "hangfire.unrelated is owned by postgres" },
        { "extra default privilege", "provisioned", "ALTER DEFAULT PRIVILEGES FOR ROLE lp_schema_owner IN SCHEMA hangfire GRANT SELECT ON TABLES TO lp_api", "default privileges of lp_schema_owner in hangfire for r: lp_api has SELECT" },
        { "global default privilege of a managed role", "provisioned", "ALTER DEFAULT PRIVILEGES FOR ROLE lp_worker GRANT SELECT ON TABLES TO PUBLIC", "default privileges of lp_worker in every schema" },
    };

    [Theory]
    [MemberData(nameof(Deviations))]
    public async Task AStateOutsideTheRoleModel_IsRefused_BeforeAnyChange(string name, string stage, string change, string expected)
    {
        if (stage != "none")
        {
            Assert.Equal(0, (await RolesAsync()).ExitCode);
        }

        if (stage == "installed")
        {
            Assert.Equal(0, (await _postgres.PsqlAsync(Database, "lp_migrator", HangfireScripts.Installer)).ExitCode);
        }

        Db.Execute(change);
        var before = State();

        var result = await RolesAsync();

        Assert.True(result.ExitCode != 0, $"{name}: the provisioning accepted it");
        Assert.Contains("the existing state differs from the role model; nothing was changed", result.Stderr, StringComparison.Ordinal);
        Assert.Contains(expected, result.Stderr, StringComparison.Ordinal);
        Assert.Equal(before, State()); // nothing created, granted or revoked
    }

    [Fact]
    public async Task ANonSuperuser_IsRefused_AndNothingIsCreated()
    {
        Db.Execute("CREATE ROLE delegated_admin LOGIN CREATEROLE");

        var result = await _postgres.PsqlAsync(Database, "delegated_admin", HangfireScripts.Roles);

        Assert.True(result.ExitCode != 0);
        Assert.Contains("run this script as a superuser (current user delegated_admin); nothing was changed", result.Stderr, StringComparison.Ordinal);
        Assert.Empty(Db.Column("SELECT rolname FROM pg_roles WHERE rolname LIKE 'lp\\_%'"));
        Assert.Empty(Db.Column("SELECT nspname FROM pg_namespace WHERE nspname = 'hangfire'"));
    }

    private Task<PsqlResult> RolesAsync() => _postgres.PsqlAsync(Database, HangfireInstallerPostgres.Superuser, HangfireScripts.Roles);

    private List<string> Memberships() => Db.Column("""
        SELECT pg_get_userbyid(roleid) || '|' || pg_get_userbyid(member) || '|admin=' || admin_option || '|inherit=' || inherit_option || '|set=' || set_option
          FROM pg_auth_members
         WHERE pg_get_userbyid(roleid) LIKE 'lp\_%' OR pg_get_userbyid(member) LIKE 'lp\_%'
         ORDER BY 1
        """);

    private List<string> DefaultPrivileges() => Db.Column("""
        SELECT coalesce(n.nspname, '*') || '|' || d.defaclobjtype::text || '|' ||
               CASE a.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_get_userbyid(a.grantee) END || '|' || a.privilege_type
          FROM pg_default_acl d LEFT JOIN pg_namespace n ON n.oid = d.defaclnamespace
          CROSS JOIN LATERAL aclexplode(d.defaclacl) a
         ORDER BY 1
        """);

    private List<string> SchemaPrivileges() => Db.Column("""
        SELECT CASE a.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_get_userbyid(a.grantee) END || '|' || a.privilege_type
          FROM pg_namespace n CROSS JOIN LATERAL aclexplode(n.nspacl) a
         WHERE n.nspname = 'hangfire' AND a.grantee <> n.nspowner
         ORDER BY 1
        """);

    /// <summary>Everything the script could change: roles and attributes, memberships, ownership and every privilege.</summary>
    private List<string> State() =>
    [
        .. Db.Column("""
            SELECT 'role ' || rolname || ' ' || rolcanlogin || rolsuper || rolcreatedb || rolcreaterole || rolreplication || rolbypassrls
              FROM pg_roles WHERE rolname LIKE 'lp\_%' OR rolname = 'intruder' ORDER BY 1
            """),
        .. Db.Column("""
            SELECT 'member ' || pg_get_userbyid(roleid) || ' ' || pg_get_userbyid(member) || ' ' || admin_option || inherit_option || set_option
              FROM pg_auth_members ORDER BY 1
            """),
        .. Db.Column("SELECT 'schema ' || nspname || ' ' || pg_get_userbyid(nspowner) || ' ' || coalesce(nspacl::text, '') FROM pg_namespace WHERE nspname = 'hangfire'"),
        .. Db.Column("""
            SELECT 'rel ' || c.relname || ' ' || pg_get_userbyid(c.relowner) || ' ' || coalesce(c.relacl::text, '')
              FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'hangfire' ORDER BY 1
            """),
        .. DefaultPrivileges().Select(row => "default " + row),
    ];
}

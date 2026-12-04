using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Hangfire.PostgreSql;
using LearningPlatform.Infrastructure.Hosting;
using LearningPlatform.IntegrationTests.Infrastructure;
using Npgsql;
using Testcontainers.PostgreSql;

namespace LearningPlatform.IntegrationTests.Notification;

/// <summary>One disposable PostgreSQL container for the installer and role tests; every test creates its own database.</summary>
public sealed class HangfireInstallerPostgres : IAsyncLifetime
{
    public const string Superuser = "postgres";

    public PostgreSqlContainer Container { get; } = new PostgreSqlBuilder(ContainersApiFactory.PostgresImage)
        .WithDatabase("hangfire_installer_tests")
        .WithUsername(Superuser)
        .WithCreateParameterModifier(parameters =>
        {
            foreach (var bindings in parameters.HostConfig?.PortBindings?.Values ?? [])
            {
                foreach (var binding in bindings)
                {
                    binding.HostIP = ContainersApiFactory.LoopbackHostIp;
                }
            }
        })
        .Build();

    public string SuperuserConnectionString => Container.GetConnectionString();

    /// <summary>A fresh, empty database (superuser connection string).</summary>
    public string NewDatabase(out string name)
    {
        name = "hf_" + Guid.NewGuid().ToString("N")[..12];
        HangfireScripts.CreateDatabase(SuperuserConnectionString, name);
        return HangfireScripts.ForDatabase(SuperuserConnectionString, name);
    }

    internal Task<PsqlResult> PsqlAsync(string database, string user, string path) => HangfireScripts.RunAsync(Container, database, user, path);

    public Task InitializeAsync() => Container.StartAsync();

    public Task DisposeAsync() => Container.DisposeAsync().AsTask();
}

/// <summary>
/// G1 S4b-1 / G1-14: the reviewed installer (<c>database/scripts/hangfire/install-hangfire-schema-v23.sql</c>) and the
/// role provisioning (<c>database/scripts/roles/provision-g1-s4b-roles.sql</c>), run with the real psql in a disposable
/// container: provenance against the referenced package, the result, idempotency, every refusal, the lock, rollback and
/// recovery, and the identities' access. Part of the Hangfire collection: the package-installer comparison calls
/// Hangfire directly, so it must not run while a Worker host test changes Hangfire's process-wide state.
/// </summary>
[Collection(HangfireCollection.Name)]
public sealed class HangfireInstallerTests(HangfireInstallerPostgres postgres) : IClassFixture<HangfireInstallerPostgres>
{
    /// <summary>The reviewed installer's SHA-256 (database/scripts/hangfire/README.md). Changing the file needs a new review.</summary>
    private const string ReviewedInstallerSha256 = "93b47ea41e752e36e349397342d8f7cbc343b0f2cd9bf2b979af994f48014a52";

    /// <summary>The referenced package assembly's SHA-256 (lib/netstandard2.0/Hangfire.PostgreSql.dll of 1.20.13).</summary>
    private const string ReviewedPackageAssemblySha256 = "2eb8a0f4cf84b8594610001f482efc447b39a9a0b17a1aa23e1e41cd7924ad70";

    private static readonly Assembly Package = typeof(PostgreSqlStorage).Assembly;

    [Fact]
    public void TheInstaller_IsTheReviewedFile_ForTheReviewedPackage()
    {
        Assert.Equal(ReviewedInstallerSha256, HangfireScripts.Sha256(File.ReadAllBytes(HangfireScripts.Installer)));
        Assert.Equal(ReviewedPackageAssemblySha256, HangfireScripts.Sha256(File.ReadAllBytes(Package.Location)));
        Assert.Equal("1.20.13", Package.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0]);
        Assert.Equal(new Version(1, 8, 25, 0), typeof(Hangfire.JobStorage).Assembly.GetName().Version);
        Assert.Equal(new Version(1, 20, 13, 0), Package.GetName().Version);
    }

    [Fact]
    public void TheInstaller_ContainsEveryEmbeddedScript_Verbatim_InOrder_EachFollowedByTheVersionUpdate()
    {
        var resources = Package.GetManifestResourceNames()
            .Select(name => Regex.Match(name, @"^Hangfire\.PostgreSql\.Scripts\.Install\.v(\d+)\.sql$"))
            .Where(match => match.Success)
            .Select(match => int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
            .Order()
            .ToList();
        Assert.Equal(Enumerable.Range(3, 21), resources); // v3..v23: the highest embedded version is the expected one
        Assert.Equal(HangfireSchema.ExpectedVersion, resources[^1]);

        var installer = File.ReadAllText(HangfireScripts.Installer, new UTF8Encoding(false));
        Assert.DoesNotContain('\r', installer);
        var position = 0;
        var previous = 1;
        foreach (var version in resources)
        {
            using var stream = Package.GetManifestResourceStream($"Hangfire.PostgreSql.Scripts.Install.v{version}.sql")!;
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            var expected = HangfireScripts.Normalize(buffer.ToArray());

            var start = $"-- >>> upstream Install.v{version}.sql\n";
            var end = $"-- <<< upstream Install.v{version}.sql\n";
            var startAt = installer.IndexOf(start, position, StringComparison.Ordinal);
            Assert.True(startAt >= 0, $"v{version}: start marker missing or out of order");
            var bodyAt = startAt + start.Length;
            var endAt = installer.IndexOf(end, bodyAt, StringComparison.Ordinal);
            Assert.True(endAt >= 0, $"v{version}: end marker missing");
            Assert.Equal(expected, installer[bodyAt..endAt]);

            var update = $"UPDATE \"hangfire\".\"schema\" SET \"version\" = {version} WHERE \"version\" = {previous};\n";
            Assert.Equal(update, installer.Substring(endAt + end.Length, update.Length));
            position = endAt + end.Length;
            previous = version;
        }

        // The embedded scripts themselves carry no transaction control and no psql meta-command (stop condition 1).
        foreach (var version in resources)
        {
            var start = installer.IndexOf($"-- >>> upstream Install.v{version}.sql\n", StringComparison.Ordinal);
            var end = installer.IndexOf($"-- <<< upstream Install.v{version}.sql\n", StringComparison.Ordinal);
            var body = installer[start..end];
            Assert.DoesNotMatch(@"(?im)^\s*(BEGIN|COMMIT|ROLLBACK|START\s+TRANSACTION|SAVEPOINT|VACUUM)\s*;", body);
            Assert.DoesNotMatch(@"(?m)^\s*\\", body);
            Assert.DoesNotMatch(@"(?i)\bCONCURRENTLY\b", body);
        }
    }

    [Fact]
    public async Task AFreshInstall_GivesVersion23_TheFingerprint_AndLpSchemaOwnerOwnsEverything()
    {
        var connectionString = postgres.NewDatabase(out var database);

        var roles = await postgres.PsqlAsync(database, HangfireInstallerPostgres.Superuser, HangfireScripts.Roles);
        var install = await postgres.PsqlAsync(database, "lp_migrator", HangfireScripts.Installer);

        Assert.True(roles.ExitCode == 0, roles.Stderr);
        Assert.True(install.ExitCode == 0, install.Stderr);
        Assert.Contains("installed and verified version 23", install.Stdout, StringComparison.Ordinal);
        var state = await HangfireSchema.ReadAsync(connectionString, CancellationToken.None);
        Assert.True(state.Matches, state.Describe());
        Assert.Equal((12L, 58L, 29L), (state.Tables, state.Columns, state.Indexes));
        Assert.Equal([23], state.Versions);
        var db = new TestDatabase(connectionString);
        Assert.Equal("lp_schema_owner", db.Single("SELECT pg_get_userbyid(nspowner) FROM pg_namespace WHERE nspname = 'hangfire'"));
        Assert.Equal(["lp_schema_owner"], db.Column(
            "SELECT DISTINCT pg_get_userbyid(c.relowner) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'hangfire'"));
        Assert.Equal("9", db.Single("SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'hangfire' AND c.relkind = 'S'"));
        Assert.Equal("True", db.Single("SELECT pg_try_advisory_lock(1819306086, 23)")); // the installer released its lock

        // The role model's privileges (L3): only lp_worker has any, DML on the tables but SELECT only on the version table.
        Assert.Equal(["lp_worker"], db.Column(
            "SELECT DISTINCT pg_get_userbyid(a.grantee) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
            "CROSS JOIN LATERAL aclexplode(c.relacl) a WHERE n.nspname = 'hangfire' AND a.grantee <> c.relowner"));
        Assert.Equal(["SELECT"], db.Column(
            "SELECT a.privilege_type FROM pg_class c CROSS JOIN LATERAL aclexplode(c.relacl) a " +
            "WHERE c.oid = 'hangfire.\"schema\"'::regclass AND pg_get_userbyid(a.grantee) = 'lp_worker'"));
        Assert.Equal(["DELETE", "INSERT", "SELECT", "UPDATE"], db.Column(
            "SELECT a.privilege_type FROM pg_class c CROSS JOIN LATERAL aclexplode(c.relacl) a " +
            "WHERE c.oid = 'hangfire.job'::regclass AND pg_get_userbyid(a.grantee) = 'lp_worker' ORDER BY 1"));
        Assert.Equal("False", db.Single("SELECT has_schema_privilege('lp_api', 'hangfire', 'USAGE')"));
    }

    [Fact]
    public async Task TheInstaller_ProducesExactlyThePackageInstallersObjects()
    {
        // Reference: the package's own installer (PostgreSqlObjectsInstaller) on another fresh database, as superuser.
        var reference = postgres.NewDatabase(out _);
        HangfireTestLogging.Discard();
        await using (var connection = new NpgsqlConnection(reference))
        {
            await connection.OpenAsync();
            PostgreSqlObjectsInstaller.Install(connection, HangfireSchema.Name);
        }

        var reviewed = postgres.NewDatabase(out var database);
        Assert.Equal(0, (await postgres.PsqlAsync(database, HangfireInstallerPostgres.Superuser, HangfireScripts.Roles)).ExitCode);
        var install = await postgres.PsqlAsync(database, "lp_migrator", HangfireScripts.Installer);
        Assert.True(install.ExitCode == 0, install.Stderr);

        var expected = HangfireScripts.CatalogSnapshot(reference);
        var actual = HangfireScripts.CatalogSnapshot(reviewed);
        Assert.Equal(expected, actual);
        Assert.Contains("ver 23", actual);
        Assert.Equal(12, actual.Count(row => row.StartsWith("rel r ", StringComparison.Ordinal)));
        Assert.Equal(58, actual.Count(row => row.StartsWith("col ", StringComparison.Ordinal)));
        Assert.Equal(29, actual.Count(row => row.StartsWith("idx ", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ARerunOnVersion23_ChangesNothing_AndSucceeds()
    {
        var connectionString = postgres.NewDatabase(out var database);
        await HangfireScripts.ProvisionAndInstallAsync(postgres.Container, database, HangfireInstallerPostgres.Superuser);
        var before = HangfireScripts.CatalogSnapshot(connectionString);

        var again = await postgres.PsqlAsync(database, "lp_migrator", HangfireScripts.Installer);
        var rolesAgain = await postgres.PsqlAsync(database, HangfireInstallerPostgres.Superuser, HangfireScripts.Roles);

        Assert.True(again.ExitCode == 0, again.Stderr);
        Assert.Contains("already installed and verified; nothing was changed", again.Stdout, StringComparison.Ordinal);
        Assert.True(rolesAgain.ExitCode == 0, rolesAgain.Stderr);
        Assert.Equal(before, HangfireScripts.CatalogSnapshot(connectionString));
    }

    public static TheoryData<string, string, string> Refusals => new()
    {
        // name, setup SQL (as superuser, after provisioning), expected message fragment
        { "missing schema", "DROP SCHEMA hangfire", "schema hangfire does not exist" },
        { "wrong owner", "ALTER SCHEMA hangfire OWNER TO postgres", "is owned by postgres, not lp_schema_owner" },
        { "foreign-owned object", "CREATE TABLE hangfire.unrelated (id int)", "1 object(s) not owned by lp_schema_owner" },
        { "partial objects", "SET ROLE lp_schema_owner; CREATE TABLE hangfire.job (id bigint)", "no version table" },
        { "other version", "SET ROLE lp_schema_owner; CREATE TABLE hangfire.\"schema\" (version int PRIMARY KEY); INSERT INTO hangfire.\"schema\" VALUES (22)", "unsupported schema version {22}" },
        { "newer version", "SET ROLE lp_schema_owner; CREATE TABLE hangfire.\"schema\" (version int PRIMARY KEY); INSERT INTO hangfire.\"schema\" VALUES (24)", "unsupported schema version {24}" },
        { "two versions", "SET ROLE lp_schema_owner; CREATE TABLE hangfire.\"schema\" (version int PRIMARY KEY); INSERT INTO hangfire.\"schema\" VALUES (22), (23)", "unsupported schema version {22,23}" },
        { "api schema usage", "GRANT USAGE ON SCHEMA hangfire TO lp_api", "schema hangfire's privileges differ from the role model" },
        { "public schema usage", "GRANT USAGE ON SCHEMA hangfire TO PUBLIC", "schema hangfire's privileges differ from the role model" },
        { "worker usage missing", "REVOKE USAGE ON SCHEMA hangfire FROM lp_worker", "schema hangfire's privileges differ from the role model" },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task AnUnexpectedState_IsRefused_AndNothingChanges(string name, string setup, string expected)
    {
        var connectionString = postgres.NewDatabase(out var database);
        Assert.Equal(0, (await postgres.PsqlAsync(database, HangfireInstallerPostgres.Superuser, HangfireScripts.Roles)).ExitCode);
        new TestDatabase(connectionString).Execute(setup);
        var before = Objects(connectionString);

        var result = await postgres.PsqlAsync(database, "lp_migrator", HangfireScripts.Installer);

        Assert.True(result.ExitCode != 0, $"{name}: the installer succeeded");
        Assert.Contains(expected, result.Stderr, StringComparison.Ordinal);
        Assert.Equal(before, Objects(connectionString));
        Assert.Equal("True", new TestDatabase(connectionString).Single("SELECT pg_try_advisory_lock(1819306086, 23)")); // lock released
    }

    [Fact]
    public async Task Version23WithDifferentObjects_IsRefused()
    {
        var connectionString = postgres.NewDatabase(out var database);
        await HangfireScripts.ProvisionAndInstallAsync(postgres.Container, database, HangfireInstallerPostgres.Superuser);
        new TestDatabase(connectionString).Execute("CREATE INDEX extra_index ON hangfire.job (createdat)");

        var result = await postgres.PsqlAsync(database, "lp_migrator", HangfireScripts.Installer);

        Assert.True(result.ExitCode != 0);
        Assert.Contains("version 23 recorded but the objects differ (tables 12, columns 58, indexes 30", result.Stderr, StringComparison.Ordinal);
    }

    public static TheoryData<string, string, string> PrivilegeDeviations => new()
    {
        // name, change after a correct installation (as superuser), expected "(unexpected n, missing m)"
        { "api reads a table", "GRANT SELECT ON hangfire.job TO lp_api", "(unexpected 1, missing 0)" },
        { "public reads a table", "GRANT SELECT ON hangfire.job TO PUBLIC", "(unexpected 1, missing 0)" },
        { "worker writes the version table", "GRANT UPDATE ON hangfire.\"schema\" TO lp_worker", "(unexpected 1, missing 0)" },
        { "worker gets a grant option", "GRANT SELECT ON hangfire.job TO lp_worker WITH GRANT OPTION", "(unexpected 1, missing 0)" },
        { "worker truncates", "GRANT TRUNCATE ON hangfire.lock TO lp_worker", "(unexpected 1, missing 0)" },
        { "worker lacks a privilege", "REVOKE DELETE ON hangfire.lock FROM lp_worker", "(unexpected 0, missing 1)" },
    };

    [Theory]
    [MemberData(nameof(PrivilegeDeviations))]
    public async Task Version23WithPrivilegesOutsideTheRoleModel_IsRefused(string name, string change, string expected)
    {
        var connectionString = postgres.NewDatabase(out var database);
        await HangfireScripts.ProvisionAndInstallAsync(postgres.Container, database, HangfireInstallerPostgres.Superuser);
        new TestDatabase(connectionString).Execute(change);

        var result = await postgres.PsqlAsync(database, "lp_migrator", HangfireScripts.Installer);

        Assert.True(result.ExitCode != 0, $"{name}: the installer accepted it");
        Assert.Contains("version 23 installed but its privileges differ from the role model " + expected, result.Stderr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutTheWorkersDefaultPrivileges_TheInstallFailsItsPostCheck_AndRollsBack()
    {
        var connectionString = postgres.NewDatabase(out var database);
        Assert.Equal(0, (await postgres.PsqlAsync(database, HangfireInstallerPostgres.Superuser, HangfireScripts.Roles)).ExitCode);
        new TestDatabase(connectionString).Execute(
            "ALTER DEFAULT PRIVILEGES FOR ROLE lp_schema_owner IN SCHEMA hangfire REVOKE ALL ON TABLES FROM lp_worker");

        var result = await postgres.PsqlAsync(database, "lp_migrator", HangfireScripts.Installer);

        Assert.True(result.ExitCode != 0);
        Assert.Contains("post-check failed", result.Stderr, StringComparison.Ordinal);
        Assert.Contains("missing privileges 12", result.Stderr, StringComparison.Ordinal);
        Assert.Empty(Objects(connectionString));
    }

    [Theory]
    [InlineData("lp_api")]
    [InlineData("lp_worker")]
    public async Task AnyIdentityButTheMigrator_IsRefused(string role)
    {
        var connectionString = postgres.NewDatabase(out var database);
        Assert.Equal(0, (await postgres.PsqlAsync(database, HangfireInstallerPostgres.Superuser, HangfireScripts.Roles)).ExitCode);

        var result = await postgres.PsqlAsync(database, role, HangfireScripts.Installer);

        Assert.True(result.ExitCode != 0);
        Assert.Contains($"{role} may not SET ROLE lp_schema_owner", result.Stderr, StringComparison.Ordinal);
        Assert.Empty(Objects(connectionString));
    }

    [Fact]
    public async Task WhileAnotherSessionHoldsTheLock_TheInstallerStopsAtOnce_ThenSucceedsOnceReleased()
    {
        var connectionString = postgres.NewDatabase(out var database);
        Assert.Equal(0, (await postgres.PsqlAsync(database, HangfireInstallerPostgres.Superuser, HangfireScripts.Roles)).ExitCode);
        await using var holder = new NpgsqlConnection(connectionString);
        await holder.OpenAsync();
        await using (var take = new NpgsqlCommand("SELECT pg_advisory_lock(1819306086, 23)", holder))
        {
            await take.ExecuteNonQueryAsync();
        }

        var blocked = await postgres.PsqlAsync(database, "lp_migrator", HangfireScripts.Installer);

        Assert.True(blocked.ExitCode != 0);
        Assert.Contains("another installation holds the installer lock", blocked.Stderr, StringComparison.Ordinal);
        Assert.Empty(Objects(connectionString));

        await using (var release = new NpgsqlCommand("SELECT pg_advisory_unlock(1819306086, 23)", holder))
        {
            await release.ExecuteNonQueryAsync();
        }

        var after = await postgres.PsqlAsync(database, "lp_migrator", HangfireScripts.Installer);
        Assert.True(after.ExitCode == 0, after.Stderr);
    }

    [Fact]
    public async Task TheInstallerLock_DoesNotCollideWithTheApplicationsSingleKeyAdvisoryLocks()
    {
        // The application's only advisory lock (UserAccountService) uses the single-bigint key space
        // (pg_advisory_xact_lock(hashtextextended(...))). PostgreSQL keeps that space apart from the two-int4 space the
        // installer uses: even the bigint built from the same two halves does not conflict.
        var connectionString = postgres.NewDatabase(out var database);
        Assert.Equal(0, (await postgres.PsqlAsync(database, HangfireInstallerPostgres.Superuser, HangfireScripts.Roles)).ExitCode);
        await using var holder = new NpgsqlConnection(connectionString);
        await holder.OpenAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await using (var take = new NpgsqlCommand(
            "SELECT pg_advisory_lock((1819306086::bigint << 32) | 23), pg_advisory_lock(23::bigint), pg_advisory_lock(1819306086::bigint), " +
            "pg_advisory_xact_lock(hashtextextended('identity.users.email:someone@example.test', 0))", holder, transaction))
        {
            await take.ExecuteNonQueryAsync();
        }

        var result = await postgres.PsqlAsync(database, "lp_migrator", HangfireScripts.Installer);

        Assert.True(result.ExitCode == 0, result.Stderr);
        await transaction.RollbackAsync();
    }

    [Fact]
    public async Task ConcurrentInstallers_LeaveExactlyOneConsistentInstallation()
    {
        var connectionString = postgres.NewDatabase(out var database);
        Assert.Equal(0, (await postgres.PsqlAsync(database, HangfireInstallerPostgres.Superuser, HangfireScripts.Roles)).ExitCode);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => postgres.PsqlAsync(database, "lp_migrator", HangfireScripts.Installer)));

        // Each run either installed, found version 23 already installed, or stopped at the lock: never anything else.
        Assert.All(results, result => Assert.True(
            (result.ExitCode == 0 && (result.Stdout.Contains("installed and verified version 23", StringComparison.Ordinal)
                                       || result.Stdout.Contains("already installed and verified", StringComparison.Ordinal)))
            || (result.ExitCode != 0 && result.Stderr.Contains("another installation holds the installer lock", StringComparison.Ordinal)),
            $"exit {result.ExitCode}: {result.Stdout} {result.Stderr}"));
        Assert.Equal(1, results.Count(result => result.Stdout.Contains("installed and verified version 23", StringComparison.Ordinal)));
        Assert.True((await HangfireSchema.ReadAsync(connectionString, CancellationToken.None)).Matches);
    }

    [Fact]
    public async Task AFailureInTheLastScript_RollsEverythingBack_AndARetrySucceeds()
    {
        var connectionString = postgres.NewDatabase(out var database);
        Assert.Equal(0, (await postgres.PsqlAsync(database, HangfireInstallerPostgres.Superuser, HangfireScripts.Roles)).ExitCode);
        var db = new TestDatabase(connectionString);

        // A disposable event trigger fails the v23 index, the installer's very last DDL statement.
        db.Execute("""
            CREATE FUNCTION public.fail_v23() RETURNS event_trigger LANGUAGE plpgsql AS $$
            DECLARE r record;
            BEGIN
                FOR r IN SELECT * FROM pg_event_trigger_ddl_commands() LOOP
                    IF r.object_identity = 'hangfire.ix_hangfire_job_statename_is_not_null' THEN
                        RAISE EXCEPTION 'injected failure';
                    END IF;
                END LOOP;
            END $$;
            CREATE EVENT TRIGGER fail_v23 ON ddl_command_end WHEN TAG IN ('CREATE INDEX') EXECUTE FUNCTION public.fail_v23();
            """);

        var failed = await postgres.PsqlAsync(database, "lp_migrator", HangfireScripts.Installer);

        Assert.True(failed.ExitCode != 0);
        Assert.Contains("injected failure", failed.Stderr, StringComparison.Ordinal);
        Assert.Empty(Objects(connectionString)); // v3..v22 rolled back with it
        Assert.Equal("True", db.Single("SELECT pg_try_advisory_lock(1819306086, 23)")); // the lock went with the session

        db.Execute("DROP EVENT TRIGGER fail_v23; DROP FUNCTION public.fail_v23()");
        var retry = await postgres.PsqlAsync(database, "lp_migrator", HangfireScripts.Installer);

        Assert.True(retry.ExitCode == 0, retry.Stderr);
        Assert.True((await HangfireSchema.ReadAsync(connectionString, CancellationToken.None)).Matches);
    }

    [Fact]
    public async Task TheIdentities_HaveExactlyTheirAccess()
    {
        var connectionString = postgres.NewDatabase(out var database);
        await HangfireScripts.ProvisionAndInstallAsync(postgres.Container, database, HangfireInstallerPostgres.Superuser);
        var api = HangfireScripts.As(connectionString, "lp_api", HangfireScripts.SetTestPassword(connectionString, "lp_api"));
        var worker = HangfireScripts.As(connectionString, "lp_worker", HangfireScripts.SetTestPassword(connectionString, "lp_worker"));
        var migrator = HangfireScripts.As(connectionString, "lp_migrator", HangfireScripts.SetTestPassword(connectionString, "lp_migrator"));

        // lp_api: no USAGE on the schema, so not even a read.
        Assert.Equal("42501", HangfireScripts.SqlState(api, "SELECT 1 FROM hangfire.job LIMIT 1"));
        Assert.Equal("42501", HangfireScripts.SqlState(api, "SELECT 1 FROM hangfire.\"schema\""));
        Assert.Equal("False", new TestDatabase(connectionString).Single("SELECT has_schema_privilege('lp_api', 'hangfire', 'USAGE')"));

        // lp_worker: DML only; every DDL and every non-DML table privilege is refused.
        Assert.Null(HangfireScripts.SqlState(worker, "SELECT count(*) FROM hangfire.job"));
        Assert.Null(HangfireScripts.SqlState(worker, "INSERT INTO hangfire.lock (resource, acquired) VALUES ('probe', now()); DELETE FROM hangfire.lock WHERE resource = 'probe'"));
        foreach (var ddl in new[]
        {
            "CREATE TABLE hangfire.x (id int)",
            "ALTER TABLE hangfire.job ADD COLUMN x int",
            "DROP TABLE hangfire.lock",
            "CREATE INDEX x ON hangfire.job (createdat)",
            "TRUNCATE hangfire.lock",
            "ALTER SEQUENCE hangfire.job_id_seq RESTART",
            "CREATE FUNCTION hangfire.f() RETURNS int LANGUAGE sql AS 'SELECT 1'",
            "DROP SCHEMA hangfire CASCADE",
        })
        {
            Assert.Equal("42501", HangfireScripts.SqlState(worker, ddl));
        }

        Assert.Equal("False", new TestDatabase(connectionString).Single("SELECT pg_has_role('lp_worker', 'lp_schema_owner', 'MEMBER')"));

        // L3: the version table is read-only for lp_worker.
        Assert.Null(HangfireScripts.SqlState(worker, "SELECT version FROM hangfire.\"schema\""));
        Assert.Equal("42501", HangfireScripts.SqlState(worker, "UPDATE hangfire.\"schema\" SET version = version"));
        Assert.Equal("42501", HangfireScripts.SqlState(worker, "DELETE FROM hangfire.\"schema\""));
        Assert.Equal("42501", HangfireScripts.SqlState(worker, "INSERT INTO hangfire.\"schema\" VALUES (24)"));

        // lp_migrator: no table access of its own (INHERIT FALSE); it acts as the owner only through SET ROLE.
        Assert.Equal("42501", HangfireScripts.SqlState(migrator, "SELECT 1 FROM hangfire.job LIMIT 1"));
        Assert.Null(HangfireScripts.SqlState(migrator, "SET ROLE lp_schema_owner; SELECT 1 FROM hangfire.job LIMIT 1"));
    }

    [Fact]
    public async Task RoleProvisioning_RefusesASchemaWithAnotherOwner()
    {
        var connectionString = postgres.NewDatabase(out var database);
        new TestDatabase(connectionString).Execute("CREATE SCHEMA hangfire");

        var result = await postgres.PsqlAsync(database, HangfireInstallerPostgres.Superuser, HangfireScripts.Roles);

        Assert.True(result.ExitCode != 0);
        Assert.Contains("nothing was changed", result.Stderr, StringComparison.Ordinal);
        Assert.Contains("schema hangfire is owned by postgres, not lp_schema_owner", result.Stderr, StringComparison.Ordinal);
    }

    private static List<string> Objects(string connectionString) => new TestDatabase(connectionString).Column(
        "SELECT c.relkind::text || ' ' || c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace " +
        "WHERE n.nspname = 'hangfire' ORDER BY 1");
}

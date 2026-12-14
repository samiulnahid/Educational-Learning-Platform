using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DotNet.Testcontainers.Containers;
using Hangfire.Logging;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// G1 S4b-1 test support for the reviewed SQL scripts. The scripts run exactly as a deployment runs them: the real
/// <c>psql</c> client inside the disposable PostgreSQL container, with <c>ON_ERROR_STOP</c>, as the named role over the
/// container's local socket. Nothing here touches a persistent database.
/// </summary>
internal static class HangfireScripts
{
    private static readonly Lazy<string> RepositoryRoot = new(FindRepositoryRoot);

    public static string Installer => Path.Combine(RepositoryRoot.Value, "database", "scripts", "hangfire", "install-hangfire-schema-v23.sql");

    public static string Roles => Path.Combine(RepositoryRoot.Value, "database", "scripts", "roles", "provision-g1-s4b-roles.sql");

    /// <summary>G3: the backup and restore-verification scripts (database/scripts/backup).</summary>
    public static string BackupScripts => Path.Combine(RepositoryRoot.Value, "database", "scripts", "backup");

    /// <summary>
    /// The superseded NON-FINAL, test-only Worker grants of G1 S4b-1 (D-4). No fixture applies them any more; G1-6a only
    /// proves that the proposed script refuses a database that has them.
    /// </summary>
    public static string TestOnlyWorkerGrants => Path.Combine(
        RepositoryRoot.Value, "backend", "tests", "LearningPlatform.IntegrationTests", "Notification", "Sql", "test-only-worker-grants.NON-FINAL.sql");

    /// <summary>G1-6a: the PROPOSED (not approved for deployment) least-privilege grants of lp_worker outside schema hangfire.</summary>
    public static string ProposedWorkerGrants => Path.Combine(RepositoryRoot.Value, "database", "scripts", "roles", "grant-g1-6-worker.PROPOSED.sql");

    /// <summary>M1: the PROPOSED (not approved for deployment) least-privilege grants of lp_api.</summary>
    public static string ProposedApiGrants => Path.Combine(RepositoryRoot.Value, "database", "scripts", "roles", "grant-m1-api.PROPOSED.sql");

    /// <summary>Runs a SQL file with the container's psql, as <paramref name="user"/>, against <paramref name="database"/>.</summary>
    public static async Task<PsqlResult> RunAsync(IContainer container, string database, string user, string hostPath)
    {
        var target = $"/tmp/{Guid.NewGuid():N}.sql";
        await container.CopyAsync(await File.ReadAllBytesAsync(hostPath), target);
        var result = await container.ExecAsync(["psql", "-X", "-v", "ON_ERROR_STOP=1", "-U", user, "-d", database, "-f", target]);
        await container.ExecAsync(["rm", "-f", target]);
        return new PsqlResult(result.ExitCode ?? -1, result.Stdout, result.Stderr);
    }

    /// <summary>Runs the role provisioning (as the container's superuser), then the installer (as lp_migrator).</summary>
    public static async Task ProvisionAndInstallAsync(IContainer container, string database, string superuser)
    {
        var roles = await RunAsync(container, database, superuser, Roles);
        Assert.True(roles.ExitCode == 0, $"Role provisioning failed: {roles.Stderr}");
        var install = await RunAsync(container, database, "lp_migrator", Installer);
        Assert.True(install.ExitCode == 0, $"Hangfire installer failed: {install.Stderr}");
    }

    /// <summary>G1-6a, test only: the schema owner's database privileges the migrations need (CREATE on the database and on public).</summary>
    public static string TestOnlySchemaOwnerDatabasePrivileges => Path.Combine(
        RepositoryRoot.Value, "backend", "tests", "LearningPlatform.IntegrationTests", "Notification", "Sql", "test-only-schema-owner-database-privileges.sql");

    /// <summary>
    /// G1-6a, the proposed migration model, in a disposable database: the roles (as the container's superuser), the schema
    /// owner's database privileges, then every EF Core migration as <c>lp_migrator</c> with <c>SET ROLE lp_schema_owner</c>
    /// (the connection's <c>Options=-c role=lp_schema_owner</c>), then the Hangfire installer as <c>lp_migrator</c>. Every
    /// application and Hangfire object is therefore created by, and owned by, the NOLOGIN schema owner.
    /// </summary>
    public static async Task MigrateAsSchemaOwnerAndInstallAsync(IContainer container, string superuserConnectionString, string database)
    {
        var superuser = new NpgsqlConnectionStringBuilder(superuserConnectionString).Username!;
        var target = ForDatabase(superuserConnectionString, database);
        var roles = await RunAsync(container, database, superuser, Roles);
        Assert.True(roles.ExitCode == 0, $"Role provisioning failed: {roles.Stderr}");
        var privileges = await RunAsync(container, database, superuser, TestOnlySchemaOwnerDatabasePrivileges);
        Assert.True(privileges.ExitCode == 0, $"The schema owner's database privileges failed: {privileges.Stderr}");
        await ContainersApiFactory.MigrateAsync(MigratorAsSchemaOwner(target));
        var install = await RunAsync(container, database, "lp_migrator", Installer);
        Assert.True(install.ExitCode == 0, $"Hangfire installer failed: {install.Stderr}");
    }

    /// <summary><c>lp_migrator</c> (a fresh test-only password) acting as <c>lp_schema_owner</c> for the whole session.</summary>
    public static string MigratorAsSchemaOwner(string superuserConnectionString) => new NpgsqlConnectionStringBuilder(
        As(superuserConnectionString, "lp_migrator", SetTestPassword(superuserConnectionString, "lp_migrator")))
    {
        Options = "-c role=lp_schema_owner",
    }.ConnectionString;

    /// <summary>G1-6a: the PROPOSED Worker grants, as the container's superuser. Run after <see cref="MigrateAsSchemaOwnerAndInstallAsync"/>.</summary>
    public static async Task ApplyProposedWorkerGrantsAsync(IContainer container, string database, string superuser)
    {
        var grants = await RunAsync(container, database, superuser, ProposedWorkerGrants);
        Assert.True(grants.ExitCode == 0, $"The proposed Worker grants failed: {grants.Stderr}");
    }

    /// <summary>M1: the PROPOSED API grants, as the container's superuser. Run after <see cref="MigrateAsSchemaOwnerAndInstallAsync"/>.</summary>
    public static async Task ApplyProposedApiGrantsAsync(IContainer container, string database, string superuser)
    {
        var grants = await RunAsync(container, database, superuser, ProposedApiGrants);
        Assert.True(grants.ExitCode == 0, $"The proposed API grants failed: {grants.Stderr}");
    }

    /// <summary>
    /// M1: <c>lp_api</c> (a fresh test-only password) on the same server and database, WITH connection pooling (the API
    /// host's connection string; <see cref="As"/> disables pooling for one-off probes).
    /// </summary>
    public static string ApiConnectionString(string superuserConnectionString, string database) =>
        new NpgsqlConnectionStringBuilder(superuserConnectionString)
        {
            Database = database,
            Username = "lp_api",
            Password = SetTestPassword(superuserConnectionString, "lp_api"),
        }.ConnectionString;

    /// <summary>Gives a login role a random, test-only password (roles are created without one) and returns it.</summary>
    public static string SetTestPassword(string superuserConnectionString, string role)
    {
        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        using var connection = new NpgsqlConnection(superuserConnectionString);
        connection.Open();
        using var command = new NpgsqlCommand($"ALTER ROLE {role} PASSWORD '{password}'", connection);
        command.ExecuteNonQuery();
        return password;
    }

    /// <summary>The same server and database as <paramref name="connectionString"/>, as another role.</summary>
    public static string As(string connectionString, string role, string password) =>
        new NpgsqlConnectionStringBuilder(connectionString) { Username = role, Password = password, Pooling = false }.ConnectionString;

    /// <summary>A connection string to another database of the same server.</summary>
    public static string ForDatabase(string connectionString, string database) =>
        new NpgsqlConnectionStringBuilder(connectionString) { Database = database, Pooling = false }.ConnectionString;

    public static void CreateDatabase(string superuserConnectionString, string database)
    {
        using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(superuserConnectionString) { Pooling = false }.ConnectionString);
        connection.Open();
        using var command = new NpgsqlCommand($"CREATE DATABASE {database}", connection);
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Every catalog fact of schema hangfire that matters for equivalence, owner-independent: relations, columns (type,
    /// nullability, default), index and constraint definitions, sequences, replica identity and the version rows.
    /// </summary>
    public static List<string> CatalogSnapshot(string connectionString)
    {
        const string sql = """
            SELECT 'rel ' || c.relkind::text || ' ' || c.relname || ' replident=' || c.relreplident::text
              FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace WHERE n.nspname = 'hangfire'
            UNION ALL
            SELECT 'col ' || c.relname || '.' || a.attname || ' ' || format_type(a.atttypid, a.atttypmod) || ' notnull=' || a.attnotnull
                   || ' default=' || coalesce(pg_get_expr(d.adbin, d.adrelid), '')
              FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
              LEFT JOIN pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum
             WHERE n.nspname = 'hangfire' AND c.relkind = 'r' AND a.attnum > 0 AND NOT a.attisdropped
            UNION ALL
            SELECT 'idx ' || pg_get_indexdef(i.indexrelid)
              FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid JOIN pg_namespace n ON n.oid = c.relnamespace
             WHERE n.nspname = 'hangfire'
            UNION ALL
            SELECT 'con ' || cl.relname || ' ' || co.conname || ' ' || pg_get_constraintdef(co.oid)
              FROM pg_constraint co JOIN pg_class cl ON cl.oid = co.conrelid JOIN pg_namespace n ON n.oid = co.connamespace
             WHERE n.nspname = 'hangfire'
            UNION ALL
            SELECT 'seq ' || c.relname || ' ' || format_type(s.seqtypid, NULL) || ' start=' || s.seqstart || ' inc=' || s.seqincrement
                   || ' min=' || s.seqmin || ' max=' || s.seqmax || ' cycle=' || s.seqcycle
              FROM pg_sequence s JOIN pg_class c ON c.oid = s.seqrelid JOIN pg_namespace n ON n.oid = c.relnamespace
             WHERE n.nspname = 'hangfire'
            UNION ALL
            SELECT 'ver ' || version FROM hangfire."schema"
            ORDER BY 1
            """;
        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();
        using var command = new NpgsqlCommand(sql, connection);
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    /// <summary>A PostgreSQL SQLSTATE from running <paramref name="sql"/>, or <c>null</c> when it succeeded.</summary>
    public static string? SqlState(string connectionString, string sql)
    {
        try
        {
            using var connection = new NpgsqlConnection(connectionString);
            connection.Open();
            using var command = new NpgsqlCommand(sql, connection);
            command.ExecuteNonQuery();
            return null;
        }
        catch (PostgresException exception)
        {
            return exception.SqlState;
        }
    }

    public static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLower(CultureInfo.InvariantCulture);

    /// <summary>The installer's normalization of an embedded script: UTF-8 BOM removed, CRLF to LF, final LF.</summary>
    public static string Normalize(byte[] resource)
    {
        var text = new UTF8Encoding(false).GetString(resource).TrimStart('﻿').Replace("\r\n", "\n", StringComparison.Ordinal);
        return text.EndsWith('\n') ? text : text + "\n";
    }

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "database", "scripts", "hangfire", "install-hangfire-schema-v23.sql")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (database/scripts/hangfire) was not found above the test output.");
    }
}

internal sealed record PsqlResult(long ExitCode, string Stdout, string Stderr);

/// <summary>
/// Hangfire keeps a process-wide log provider (S4b-0 finding): after a Worker host is disposed it may still point at
/// that host's disposed logger factory, and a Hangfire type first used afterwards fails in its static initializer. Tests
/// that call Hangfire directly, outside a running host, reset it to a provider that discards everything first.
/// </summary>
internal static class HangfireTestLogging
{
    public static void Discard() => LogProvider.SetCurrentLogProvider(new DiscardLogProvider());

    private sealed class DiscardLogProvider : ILogProvider
    {
        public ILog GetLogger(string name) => new Discard();

        private sealed class Discard : ILog
        {
            public bool Log(LogLevel logLevel, Func<string>? messageFunc, Exception? exception = null) => false;
        }
    }
}

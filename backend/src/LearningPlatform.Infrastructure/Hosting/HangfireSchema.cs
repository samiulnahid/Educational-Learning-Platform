using Npgsql;

namespace LearningPlatform.Infrastructure.Hosting;

/// <summary>
/// The Hangfire PostgreSQL schema the Worker requires (G1-14, owner decisions of 2026-12-04): exactly
/// <see cref="ExpectedVersion"/> in <c>hangfire.schema</c> and the object fingerprint the reviewed installer
/// (<c>database/scripts/hangfire/install-hangfire-schema-v23.sql</c>) produces for Hangfire.PostgreSql 1.20.13. The Worker
/// never creates or changes the schema (<c>PrepareSchemaIfNecessary = false</c>); a privileged deployment step installs
/// it. The fingerprint counts only catalog objects: ordinary or partitioned tables, their live columns (a dropped column
/// is excluded) and indexes (primary-key and unique indexes included). A package upgrade changes these values and needs
/// a new reviewed installer.
/// </summary>
public static class HangfireSchema
{
    public const string Name = "hangfire";

    /// <summary>The single row of <c>hangfire.schema</c> after the v3–v23 scripts of Hangfire.PostgreSql 1.20.13.</summary>
    public const int ExpectedVersion = 23;

    public const long ExpectedTables = 12;
    public const long ExpectedColumns = 58;
    public const long ExpectedIndexes = 29;

    // pg_catalog is readable by every role, so the Worker's identity needs no extra grant for the fingerprint; reading
    // hangfire.schema uses its ordinary SELECT on the Hangfire tables.
    private const string FingerprintSql = """
        SELECT
            (SELECT count(*) FROM pg_catalog.pg_class c WHERE c.relnamespace = n.oid AND c.relkind IN ('r', 'p')),
            (SELECT count(*) FROM pg_catalog.pg_attribute a JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
              WHERE c.relnamespace = n.oid AND c.relkind IN ('r', 'p') AND a.attnum > 0 AND NOT a.attisdropped),
            (SELECT count(*) FROM pg_catalog.pg_class c WHERE c.relnamespace = n.oid AND c.relkind IN ('i', 'I')),
            to_regclass('hangfire.schema') IS NOT NULL
        FROM pg_catalog.pg_namespace n
        WHERE n.nspname = 'hangfire'
        """;

    private const string VersionsSql = "SELECT version FROM hangfire.schema ORDER BY version";

    /// <summary>
    /// Reads the schema's state on its own connection. Throws on any database error (unreachable, permission denied):
    /// callers turn that into a fixed, detail-free failure.
    /// </summary>
    public static async Task<HangfireSchemaState> ReadAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        long tables, columns, indexes;
        bool hasSchemaTable;
        await using (var fingerprint = new NpgsqlCommand(FingerprintSql, connection))
        await using (var reader = await fingerprint.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken))
            {
                return HangfireSchemaState.Missing;
            }

            tables = reader.GetInt64(0);
            columns = reader.GetInt64(1);
            indexes = reader.GetInt64(2);
            hasSchemaTable = reader.GetBoolean(3);
        }

        var versions = new List<int>();
        if (hasSchemaTable)
        {
            await using var command = new NpgsqlCommand(VersionsSql, connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                versions.Add(reader.GetInt32(0));
            }
        }

        return new HangfireSchemaState(true, versions, tables, columns, indexes);
    }
}

/// <summary>What <see cref="HangfireSchema.ReadAsync"/> found: counts and versions only (no names, no data).</summary>
public sealed record HangfireSchemaState(bool SchemaExists, IReadOnlyList<int> Versions, long Tables, long Columns, long Indexes)
{
    public static HangfireSchemaState Missing { get; } = new(false, [], 0, 0, 0);

    /// <summary>Exactly one version row, equal to the expected version, and the expected fingerprint.</summary>
    public bool Matches =>
        SchemaExists
        && Versions is [HangfireSchema.ExpectedVersion]
        && Tables == HangfireSchema.ExpectedTables
        && Columns == HangfireSchema.ExpectedColumns
        && Indexes == HangfireSchema.ExpectedIndexes;

    /// <summary>A fixed, non-sensitive summary for logs.</summary>
    public string Describe() => SchemaExists
        ? $"versions [{string.Join(",", Versions)}], tables {Tables}, columns {Columns}, indexes {Indexes}"
        : "no hangfire schema";
}

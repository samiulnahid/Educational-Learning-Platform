using System.Globalization;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>Direct SQL against a disposable test database (never the developer's database).</summary>
public sealed class TestDatabase(string connectionString)
{
    public string Single(string sql) => Assert.Single(Column(sql));

    public List<string> Column(string sql) => Rows(sql).Select(row => row[0]).ToList();

    public List<string[]> Rows(string sql)
    {
        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();
        using var command = new NpgsqlCommand(sql, connection);
        using var reader = command.ExecuteReader();
        var rows = new List<string[]>();
        while (reader.Read())
        {
            var row = new string[reader.FieldCount];
            for (var i = 0; i < reader.FieldCount; i++)
            {
                row[i] = reader.IsDBNull(i) ? "<null>"
                    : reader.GetValue(i) is DateTime dt ? new DateTimeOffset(DateTime.SpecifyKind(dt, DateTimeKind.Utc)).ToString("O", CultureInfo.InvariantCulture)
                    : reader.GetValue(i) is DateTimeOffset dto ? dto.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)
                    : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture)!;
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <param name="sql">The statements to run.</param>
    /// <param name="commandTimeoutSeconds">The command timeout (Npgsql's default 30 s); bulk seeding passes more.</param>
    public void Execute(string sql, int commandTimeoutSeconds = 30)
    {
        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();
        using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = commandTimeoutSeconds };
        command.ExecuteNonQuery();
    }

    /// <summary>A <c>timestamptz</c> column read back as a UTC instant.</summary>
    public DateTimeOffset Instant(string sql) => DateTimeOffset.Parse(Single(sql), CultureInfo.InvariantCulture);
}

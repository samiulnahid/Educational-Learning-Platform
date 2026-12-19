using System.Diagnostics;
using System.Text.Json;
using LearningPlatform.IntegrationTests.Infrastructure;
using Testcontainers.PostgreSql;

namespace LearningPlatform.IntegrationTests.Operations;

/// <summary>
/// G3: the real backup and restore-verification scripts (database/scripts/backup), run with bash against a disposable
/// source database (every EF Core migration applied, plus marker rows standing in for secrets). The verification
/// restores into its own network-less container; these tests check its verdicts, its refusals, its report's privacy
/// and that it removes the container it created.
/// </summary>
public sealed class BackupRestoreVerificationTests(BackupSourceFixture source) : IClassFixture<BackupSourceFixture>, IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("lp-g3-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public async Task BackupThenVerify_RestoresAndEqualsTheManifest_Passes()
    {
        var backup = await BackupAsync("full");
        var verify = await VerifyAsync("full", "full.verify");

        Assert.Equal(0, verify.Exit);
        using var report = Report("full.verify");
        var root = report.RootElement;
        Assert.Equal("PASS", root.GetProperty("result").GetString());
        Assert.Equal("manifest", root.GetProperty("mode").GetString());
        Assert.Equal("none", root.GetProperty("network").GetString());
        var limits = root.GetProperty("limits"); // the defaults, observed on the container with docker inspect
        Assert.Equal(2048, limits.GetProperty("tmpfsMiB").GetInt32());
        Assert.Equal(4096, limits.GetProperty("memoryMiB").GetInt32());
        Assert.True(limits.GetProperty("observed").GetBoolean());
        Assert.Equal("ok", root.GetProperty("archive").GetProperty("signature").GetString());
        Assert.Equal(0, root.GetProperty("restore").GetProperty("exitCode").GetInt32());
        Assert.True(root.GetProperty("restore").GetProperty("containerRemoved").GetBoolean());
        Assert.Equal(int.Parse(source.Database.Single("SELECT count(*) FROM public.__ef_migrations_history")),
            root.GetProperty("restored").GetProperty("migrations").GetInt32());
        Assert.Equal(source.Database.Single("SELECT max(migration_id) FROM public.__ef_migrations_history"),
            root.GetProperty("restored").GetProperty("lastMigration").GetString());
        Assert.Equal(0, root.GetProperty("mismatchCount").GetInt32());
        Assert.Equal(0, await ContainersOfRunAsync(root.GetProperty("runId").GetString()!));

        // Privacy: the markers (key XML, a key name) are only in the (compressed) archive, never in a text output.
        AssertNoMarker(backup, verify, "full.manifest.tsv", "full.dump.sha256", "full.verify.json", "full.verify.txt");

        // Every output is private (umask 077). Only checkable where the file system keeps POSIX modes: Git Bash on
        // NTFS reports 0644 whatever the umask, so on Windows this check does not apply.
        if (!OperatingSystem.IsWindows())
        {
            foreach (var file in new[] { "full.dump", "full.dump.sha256", "full.manifest.tsv", "full.verify.json", "full.verify.txt" })
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(_dir, file)));
            }
        }
    }

    [Fact]
    public async Task Verify_AnArchiveWithoutTheSignature_FailsBeforeStartingAContainer()
    {
        await BackupAsync("sig");
        var bytes = File.ReadAllBytes(Path.Combine(_dir, "sig.dump"));
        bytes[0] = (byte)'X';
        File.WriteAllBytes(Path.Combine(_dir, "sig.dump"), bytes);

        var verify = await VerifyAsync("sig", "sig.verify");

        Assert.Equal(1, verify.Exit);
        using var report = Report("sig.verify");
        Assert.Equal("FAIL", report.RootElement.GetProperty("result").GetString());
        Assert.Equal("invalid", report.RootElement.GetProperty("archive").GetProperty("signature").GetString());
        Assert.Equal(JsonValueKind.Null, report.RootElement.GetProperty("restore").GetProperty("exitCode").ValueKind);
        Assert.Equal(JsonValueKind.Null, report.RootElement.GetProperty("network").ValueKind); // never observed, so not claimed
        Assert.Equal(0, await ContainersOfRunAsync(report.RootElement.GetProperty("runId").GetString()!));
    }

    [Fact]
    public async Task Verify_AChangedArchive_FailsOnTheSha256()
    {
        await BackupAsync("hash");
        var path = Path.Combine(_dir, "hash.dump");
        var bytes = File.ReadAllBytes(path);
        bytes[bytes.Length / 2] ^= 0xFF;
        File.WriteAllBytes(path, bytes);

        var verify = await VerifyAsync("hash", "hash.verify");

        Assert.Equal(1, verify.Exit);
        using var report = Report("hash.verify");
        Assert.Equal("SHA-256 mismatch", report.RootElement.GetProperty("reason").GetString());
        Assert.Equal(JsonValueKind.Null, report.RootElement.GetProperty("restore").GetProperty("exitCode").ValueKind);
    }

    [Fact]
    public async Task Verify_ACorruptArchiveWithAMatchingHash_FailsTheRestore_AndRemovesItsContainer()
    {
        await BackupAsync("corrupt");
        var path = Path.Combine(_dir, "corrupt.dump");
        var bytes = File.ReadAllBytes(path);
        File.WriteAllBytes(path, bytes[..(bytes.Length / 2)]); // a truncated archive (still PGDMP)
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));

        var verify = await RunAsync("verify-backup.sh", "--archive", Bash(path), "--restore-only", "--sha256", hash, "--report", Bash(Path.Combine(_dir, "corrupt.verify")));

        Assert.Equal(1, verify.Exit);
        using var report = Report("corrupt.verify");
        var root = report.RootElement;
        Assert.Equal("FAIL", root.GetProperty("result").GetString());
        Assert.StartsWith("pg_restore failed", root.GetProperty("reason").GetString(), StringComparison.Ordinal);
        Assert.NotEqual(0, root.GetProperty("restore").GetProperty("exitCode").GetInt32());
        Assert.True(root.GetProperty("restore").GetProperty("containerRemoved").GetBoolean());
        Assert.Equal(0, await ContainersOfRunAsync(root.GetProperty("runId").GetString()!));
        AssertNoMarker(verify, "corrupt.verify.json", "corrupt.verify.txt");
    }

    [Fact]
    public async Task Verify_AMigrationMissingFromTheRestore_Fails()
    {
        await BackupAsync("migration");
        File.AppendAllText(Path.Combine(_dir, "migration.manifest.tsv"), "LPINV\tmigration\t20991231235959_Not_In_The_Archive\t10.0.14\n");

        var verify = await VerifyAsync("migration", "migration.verify");

        Assert.Equal(1, verify.Exit);
        using var report = Report("migration.verify");
        Assert.Equal("the restore differs from the manifest", report.RootElement.GetProperty("reason").GetString());
        Assert.Equal(["missing in restore: migration 20991231235959_Not_In_The_Archive"], Mismatches(report));
    }

    [Fact]
    public async Task Verify_AnArchiveAgainstALaterManifest_ReportsTheSchemaAndDataDifferences()
    {
        // The drift database is this test's own: archive A, then a schema and a data change, then manifest B.
        await BackupAsync("before", BackupSourceFixture.DriftDatabase);
        source.Drift.Execute("ALTER TABLE probe.items ADD COLUMN extra integer; INSERT INTO probe.items (id, label) VALUES (3, 'three')");
        await BackupAsync("after", BackupSourceFixture.DriftDatabase);
        var hashBefore = File.ReadAllText(Path.Combine(_dir, "before.dump.sha256")).Split(' ')[0];
        var manifest = File.ReadAllLines(Path.Combine(_dir, "after.manifest.tsv"))
            .Select(line => line.StartsWith("LPMANIFEST\tarchive_sha256\t", StringComparison.Ordinal) ? $"LPMANIFEST\tarchive_sha256\t{hashBefore}" : line);
        File.WriteAllLines(Path.Combine(_dir, "mixed.manifest.tsv"), manifest);

        var verify = await RunAsync("verify-backup.sh", "--archive", Bash(Path.Combine(_dir, "before.dump")),
            "--manifest", Bash(Path.Combine(_dir, "mixed.manifest.tsv")), "--report", Bash(Path.Combine(_dir, "mixed.verify")));

        Assert.Equal(1, verify.Exit);
        using var report = Report("mixed.verify");
        Assert.Equal(
            ["different: rows probe.items", "missing in restore: column probe.items.extra"],
            Mismatches(report));
    }

    /// <summary>
    /// M2: the only rewrite applied before hashing is PostgreSQL's own array-cast rewrite (CHECK constraints, partial
    /// indexes and, since L3.2a B2, trigger WHEN conditions). A change of grouping, of a string literal (even whitespace
    /// only, also inside a rewritten IN list), or of a cast type must still fail. (The PASS test covers the rewrite
    /// itself: the migrated schema has 24 CHECK constraints, 4 partial indexes and L3.1's trigger
    /// content.versions.trg_versions_video_ready that PostgreSQL re-renders on restore.)
    /// </summary>
    [Theory]
    [InlineData("grouping",
        "ALTER TABLE m2.t ADD CONSTRAINT ck CHECK ((a OR b) AND c)",
        "ALTER TABLE m2.t DROP CONSTRAINT ck, ADD CONSTRAINT ck CHECK (a OR (b AND c))",
        "different: constraint m2.t.ck")]
    [InlineData("literal",
        "ALTER TABLE m2.t ADD CONSTRAINT ck CHECK (s IN ('Draft', 'Published'))",
        "ALTER TABLE m2.t DROP CONSTRAINT ck, ADD CONSTRAINT ck CHECK (s IN ('Draft', 'Pub lished'))",
        "different: constraint m2.t.ck")]
    [InlineData("cast",
        "ALTER TABLE m2.t ADD CONSTRAINT ck CHECK (x::date >= '2026-01-01')",
        "ALTER TABLE m2.t DROP CONSTRAINT ck, ADD CONSTRAINT ck CHECK (x::timestamp >= '2026-01-01')",
        "different: constraint m2.t.ck")]
    [InlineData("partial_index",
        "CREATE INDEX ix ON m2.t (a) WHERE s IN ('Draft', 'Submitted')",
        "DROP INDEX m2.ix; CREATE INDEX ix ON m2.t (a) WHERE s IN ('Draft', 'Submitted ')",
        "different: index m2.ix")]
    [InlineData("trigger_when",
        TriggerFunction + "CREATE TRIGGER tg BEFORE UPDATE ON m2.t FOR EACH ROW WHEN (NEW.s IN ('Submitted', 'Published')) EXECUTE FUNCTION m2.f()",
        "DROP TRIGGER tg ON m2.t; CREATE TRIGGER tg BEFORE UPDATE ON m2.t FOR EACH ROW WHEN (NEW.s IN ('Submitted', 'Publish ed')) EXECUTE FUNCTION m2.f()",
        "different: trigger m2.t.tg")]
    public async Task Verify_ACheckOrPartialIndexThatDiffersInMeaning_Fails(string name, string before, string after, string expected)
    {
        var database = $"lp_m2_{name}";
        var db = source.CreateDatabase(database);
        db.Execute($"CREATE SCHEMA m2; CREATE TABLE m2.t (a boolean, b boolean, c boolean, s varchar(20), x timestamptz); {before}");
        await BackupAsync($"{name}-before", database);
        db.Execute(after);
        await BackupAsync($"{name}-after", database);
        var hashBefore = File.ReadAllText(Path.Combine(_dir, $"{name}-before.dump.sha256")).Split(' ')[0];
        File.WriteAllLines(Path.Combine(_dir, $"{name}-mixed.manifest.tsv"), File.ReadAllLines(Path.Combine(_dir, $"{name}-after.manifest.tsv"))
            .Select(line => line.StartsWith("LPMANIFEST\tarchive_sha256\t", StringComparison.Ordinal) ? $"LPMANIFEST\tarchive_sha256\t{hashBefore}" : line));

        var verify = await RunAsync("verify-backup.sh", "--archive", Bash(Path.Combine(_dir, $"{name}-before.dump")),
            "--manifest", Bash(Path.Combine(_dir, $"{name}-mixed.manifest.tsv")), "--report", Bash(Path.Combine(_dir, $"{name}.verify")));

        Assert.Equal(1, verify.Exit);
        using var report = Report($"{name}.verify");
        Assert.Equal([expected], Mismatches(report));
    }

    private const string TriggerFunction = "CREATE FUNCTION m2.f() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN RETURN NEW; END; $$; ";

    /// <summary>
    /// Regression (L3.2a B2): a trigger whose WHEN condition compares a varchar column with an IN list (the form of L3.1's
    /// content.versions.trg_versions_video_ready) is re-rendered by PostgreSQL on restore, exactly like a CHECK
    /// constraint; the inventory applies the same array-cast rewrite to it, so an unchanged trigger passes. Before the
    /// fix its digest differed ("different: trigger m2.t.tg"). A trigger without a WHEN condition is compared unchanged.
    /// </summary>
    [Fact]
    public async Task Verify_ATriggerWhenConditionWithAnInList_IsRestoredUnchanged_AndPasses()
    {
        const string database = "lp_m2_trigger_pass";
        var db = source.CreateDatabase(database);
        db.Execute("CREATE SCHEMA m2; CREATE TABLE m2.t (s varchar(20)); " + TriggerFunction +
                   "CREATE TRIGGER tg BEFORE UPDATE ON m2.t FOR EACH ROW " +
                   "WHEN (OLD.s IS DISTINCT FROM NEW.s AND NEW.s IN ('Submitted', 'Published')) EXECUTE FUNCTION m2.f(); " +
                   "CREATE TRIGGER tg_plain BEFORE DELETE ON m2.t FOR EACH ROW EXECUTE FUNCTION m2.f()");
        await BackupAsync("trigger-pass", database);

        var verify = await VerifyAsync("trigger-pass", "trigger-pass.verify");

        using var report = Report("trigger-pass.verify");
        Assert.Equal([], Mismatches(report));
        Assert.Equal(0, verify.Exit);
        Assert.Equal("PASS", report.RootElement.GetProperty("result").GetString());
        Assert.Contains("LPINV\ttrigger\tm2.t.tg\t", File.ReadAllText(Path.Combine(_dir, "trigger-pass.manifest.tsv")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_AManifestWithADuplicateKey_FailsBeforeStartingAContainer()
    {
        await BackupAsync("dup");
        var manifest = Path.Combine(_dir, "dup.manifest.tsv");
        File.AppendAllText(manifest, File.ReadAllLines(manifest).First(line => line.StartsWith("LPINV\tmeta\t", StringComparison.Ordinal)) + "\n");

        var verify = await VerifyAsync("dup", "dup.verify");

        Assert.Equal(1, verify.Exit);
        using var report = Report("dup.verify");
        Assert.Equal("the manifest has duplicate inventory keys", report.RootElement.GetProperty("reason").GetString());
        Assert.Equal(["duplicate key in manifest: meta server_major"], Mismatches(report));
        Assert.Equal(JsonValueKind.Null, report.RootElement.GetProperty("restore").GetProperty("exitCode").ValueKind);
        Assert.Equal(0, await ContainersOfRunAsync(report.RootElement.GetProperty("runId").GetString()!));
    }

    [Fact]
    public async Task Verify_AContainerCreatedButNeverStarted_IsFoundByItsRunLabelAndRemoved()
    {
        await BackupAsync("nostart");
        // A docker shim first on PATH: "docker run" only creates the container, then fails as a failed start would.
        var shims = Directory.CreateDirectory(Path.Combine(_dir, "shim")).FullName;
        var shim = Path.Combine(shims, "docker");
        await File.WriteAllTextAsync(shim, string.Join('\n',
            "#!/usr/bin/env bash",
            "real=\"$(PATH=\"${PATH#*:}\" command -v docker)\"",
            "if [[ \"$1\" == run ]]; then",
            "  shift; args=(); for a in \"$@\"; do [[ \"$a\" == -d ]] || args+=(\"$a\"); done",
            "  \"$real\" create \"${args[@]}\" >/dev/null 2>&1",
            "  exit 125",
            "fi",
            "exec \"$real\" \"$@\"",
            string.Empty));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(shim, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        var verify = await RunBashAsync("-c", "shims=\"$(cygpath -u \"$1\" 2>/dev/null || printf '%s' \"$1\")\"; shift; PATH=\"$shims:$PATH\" exec bash \"$@\"",
            "with-shim", Bash(shims), Script("verify-backup.sh"), "--archive", Bash(Path.Combine(_dir, "nostart.dump")),
            "--manifest", Bash(Path.Combine(_dir, "nostart.manifest.tsv")), "--report", Bash(Path.Combine(_dir, "nostart.verify")));

        Assert.Equal(1, verify.Exit);
        using var report = Report("nostart.verify");
        var root = report.RootElement;
        Assert.Equal("the disposable container could not be started", root.GetProperty("reason").GetString());
        Assert.Equal("none", root.GetProperty("network").GetString()); // the created container passed the identity check
        Assert.True(root.GetProperty("restore").GetProperty("containerRemoved").GetBoolean());
        Assert.Equal(0, await ContainersOfRunAsync(root.GetProperty("runId").GetString()!));
    }

    /// <summary>
    /// M1: a backup interrupted by SIGTERM while pg_dump runs (held at a table lock) removes its partial archive and
    /// creates nothing else; its read-only session in the source then ends once the lock is released.
    /// </summary>
    [Fact]
    public async Task Backup_InterruptedBySigterm_RemovesItsPartialArchive()
    {
        const string database = "lp_interrupt";
        var db = source.CreateDatabase(database);
        db.Execute("CREATE SCHEMA probe; CREATE TABLE probe.blocked (id integer)");
        await using var holder = new Npgsql.NpgsqlConnection(source.ConnectionStringFor(database));
        await holder.OpenAsync();
        await using (var lockTable = new Npgsql.NpgsqlCommand("BEGIN; LOCK TABLE probe.blocked IN ACCESS EXCLUSIVE MODE", holder))
        {
            await lockTable.ExecuteNonQueryAsync();
        }

        var go = Path.Combine(_dir, "go");
        var run = RunBashAsync("-c", "script=$1; go=$2; shift 2; bash \"$script\" \"$@\" & pid=$!; while [ ! -e \"$go\" ]; do sleep 0.2; done; kill -TERM \"$pid\"; wait \"$pid\"",
            "interrupt", Script("backup-with-manifest.sh"), Bash(go), "--container", source.ContainerId, "--out-dir", Bash(_dir),
            "--name", "interrupted", "--database", database);
        bool partialArchiveSeen;
        try
        {
            await WaitUntilAsync(() => db.Single("SELECT count(*) FROM pg_stat_activity WHERE application_name = 'pg_dump' AND wait_event_type = 'Lock'") == "1");
            partialArchiveSeen = File.Exists(Path.Combine(_dir, "interrupted.dump"));
        }
        finally
        {
            await File.WriteAllTextAsync(go, string.Empty); // always lets the wrapper send SIGTERM, so nothing keeps running
        }

        var backup = await run;

        Assert.True(partialArchiveSeen, "the partial archive should exist while pg_dump waits");
        Assert.Equal(143, backup.Exit);
        Assert.Empty(Directory.GetFiles(_dir, "interrupted*"));
        await using (var release = new Npgsql.NpgsqlCommand("ROLLBACK", holder))
        {
            await release.ExecuteNonQueryAsync(); // the orphaned server-side session then ends at its next output
        }

        await WaitUntilAsync(() => db.Single("SELECT count(*) FROM pg_stat_activity WHERE application_name = 'pg_dump'") == "0");
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 240 && !condition(); attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250));
        }

        Assert.True(condition(), "the condition was not reached within 60 seconds");
    }

    [Fact]
    public async Task VerifyRestoreOnly_ABackupWithoutAManifest_IsRestoredButNotCompared()
    {
        await BackupAsync("legacy");
        var hash = File.ReadAllText(Path.Combine(_dir, "legacy.dump.sha256")).Split(' ')[0];

        // Also: explicitly chosen resource limits reach the container (checked with docker inspect before the restore).
        var verify = await RunAsync("verify-backup.sh", "--archive", Bash(Path.Combine(_dir, "legacy.dump")), "--restore-only",
            "--sha256", hash, "--report", Bash(Path.Combine(_dir, "legacy.verify")), "--tmpfs-mib", "1024", "--memory-mib", "2048");

        Assert.Equal(0, verify.Exit);
        using var report = Report("legacy.verify");
        Assert.Equal("RESTORED_ONLY", report.RootElement.GetProperty("result").GetString());
        Assert.Equal("restore-only", report.RootElement.GetProperty("mode").GetString());
        var limits = report.RootElement.GetProperty("limits");
        Assert.Equal(1024, limits.GetProperty("tmpfsMiB").GetInt32());
        Assert.Equal(2048, limits.GetProperty("memoryMiB").GetInt32());
        Assert.True(limits.GetProperty("observed").GetBoolean());
        Assert.Contains("NOT compared", File.ReadAllText(Path.Combine(_dir, "legacy.verify.txt")), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--database", "learning_platform")]
    [InlineData("--container", "learning-platform-postgres-1")]
    [InlineData("--target", "learning_platform")]
    public async Task Verify_AnyOptionNamingARestoreTarget_IsRefused_AndWritesNothing(string option, string value)
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "a.dump"), "PGDMP");
        await File.WriteAllTextAsync(Path.Combine(_dir, "a.manifest.tsv"), string.Empty);

        var verify = await RunAsync("verify-backup.sh", "--archive", Bash(Path.Combine(_dir, "a.dump")),
            "--manifest", Bash(Path.Combine(_dir, "a.manifest.tsv")), "--report", Bash(Path.Combine(_dir, "a.verify")), option, value);

        Assert.Equal(2, verify.Exit);
        Assert.Contains("restore target is always a disposable container", verify.Stderr, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_dir, "a.verify.json")));
        Assert.False(File.Exists(Path.Combine(_dir, "a.verify.txt")));
    }

    [Theory]
    [InlineData("--tmpfs-mib", "2g")]              // only whole MiB: never a Docker size string
    [InlineData("--tmpfs-mib", "010")]             // no leading zero (no octal surprises)
    [InlineData("--memory-mib", "4096,rw")]        // no Docker option text
    [InlineData("--tmpfs-mib", "128")]             // below the minimum
    [InlineData("--memory-mib", "200000")]         // above the maximum
    [InlineData("--tmpfs-mib", "3584")]            // the default 4096 MiB memory would not exceed it by 1024 MiB
    public async Task Verify_AnInvalidResourceLimit_IsRefused_AndWritesNothing(string option, string value)
    {
        await File.WriteAllTextAsync(Path.Combine(_dir, "l.dump"), "PGDMP");
        await File.WriteAllTextAsync(Path.Combine(_dir, "l.manifest.tsv"), string.Empty);

        var verify = await RunAsync("verify-backup.sh", "--archive", Bash(Path.Combine(_dir, "l.dump")),
            "--manifest", Bash(Path.Combine(_dir, "l.manifest.tsv")), "--report", Bash(Path.Combine(_dir, "l.verify")), option, value);

        Assert.Equal(2, verify.Exit);
        Assert.False(File.Exists(Path.Combine(_dir, "l.verify.json")));
        Assert.False(File.Exists(Path.Combine(_dir, "l.verify.txt")));
    }

    [Fact]
    public async Task Verify_AnExistingReport_IsNeverOverwritten()
    {
        await BackupAsync("keep");
        var existing = Path.Combine(_dir, "keep.verify.txt");
        await File.WriteAllTextAsync(existing, "an earlier report");

        var verify = await VerifyAsync("keep", "keep.verify");

        Assert.Equal(2, verify.Exit);
        Assert.Equal("an earlier report", await File.ReadAllTextAsync(existing));
        Assert.False(File.Exists(Path.Combine(_dir, "keep.verify.json"))); // the claimed sibling is released
    }

    [Fact]
    public async Task Backup_AnExistingFile_IsNeverOverwritten()
    {
        var existing = Path.Combine(_dir, "taken.manifest.tsv");
        await File.WriteAllTextAsync(existing, "an earlier manifest");

        var backup = await RunAsync("backup-with-manifest.sh", "--container", source.ContainerId, "--out-dir", Bash(_dir), "--name", "taken",
            "--database", BackupSourceFixture.SourceDatabase);

        Assert.Equal(2, backup.Exit);
        Assert.Equal("an earlier manifest", await File.ReadAllTextAsync(existing));
        Assert.False(File.Exists(Path.Combine(_dir, "taken.dump")));
    }

    [Fact]
    public async Task Backup_AFailure_RemovesItsOwnPartialOutputs_AndShowsNoDiagnostics()
    {
        var backup = await RunAsync("backup-with-manifest.sh", "--container", source.ContainerId, "--out-dir", Bash(_dir), "--name", "broken",
            "--database", "no_such_database");

        Assert.Equal(1, backup.Exit);
        Assert.Empty(Directory.GetFiles(_dir));
        Assert.DoesNotContain("no_such_database", backup.Stderr, StringComparison.Ordinal); // psql's message is withheld
    }

    // ------------------------------------------------------------------ helpers

    private async Task<ScriptResult> BackupAsync(string name, string database = BackupSourceFixture.SourceDatabase)
    {
        var result = await RunAsync("backup-with-manifest.sh", "--container", source.ContainerId, "--out-dir", Bash(_dir), "--name", name, "--database", database);
        Assert.True(result.Exit == 0, $"backup failed: {result.Stdout} {result.Stderr}");
        return result;
    }

    private Task<ScriptResult> VerifyAsync(string name, string reportName) => RunAsync("verify-backup.sh",
        "--archive", Bash(Path.Combine(_dir, $"{name}.dump")), "--manifest", Bash(Path.Combine(_dir, $"{name}.manifest.tsv")),
        "--report", Bash(Path.Combine(_dir, reportName)));

    private JsonDocument Report(string name) => JsonDocument.Parse(File.ReadAllText(Path.Combine(_dir, $"{name}.json")));

    private static string[] Mismatches(JsonDocument report) =>
        [.. report.RootElement.GetProperty("mismatches").EnumerateArray().Select(item => item.GetString()!).Order(StringComparer.Ordinal)];

    private void AssertNoMarker(ScriptResult first, params string[] files) => AssertNoMarker(first, null, files);

    private void AssertNoMarker(ScriptResult first, ScriptResult? second, params string[] files)
    {
        foreach (var text in new[] { first.Stdout, first.Stderr, second?.Stdout ?? string.Empty, second?.Stderr ?? string.Empty }
                     .Concat(files.Select(file => File.ReadAllText(Path.Combine(_dir, file)))))
        {
            Assert.DoesNotContain(BackupSourceFixture.Marker, text, StringComparison.Ordinal);
            Assert.DoesNotContain(BackupSourceFixture.KeyNameMarker, text, StringComparison.Ordinal);
        }
    }

    /// <summary>Containers (running or not) that carry this verification run's label.</summary>
    private static async Task<int> ContainersOfRunAsync(string runId)
    {
        var start = new ProcessStartInfo("docker", ["ps", "-aq", "--filter", $"label=org.learning-platform.run={runId}"])
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        using var process = Process.Start(start)!;
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.Equal(0, process.ExitCode);
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
    }

    private static string Bash(string path) => path.Replace('\\', '/');

    private static Task<ScriptResult> RunAsync(string script, params string[] arguments) =>
        RunBashAsync([Script(script), .. arguments]);

    private static string Script(string name) => Bash(Path.Combine(HangfireScripts.BackupScripts, name));

    /// <summary>Runs bash with these arguments; on timeout the whole process tree is killed before the test fails.</summary>
    private static async Task<ScriptResult> RunBashAsync(params string[] arguments)
    {
        var start = new ProcessStartInfo(BashExecutable.Value)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync();
            throw new TimeoutException($"bash {string.Join(' ', arguments)} did not finish within 5 minutes; its process tree was killed.");
        }

        return new ScriptResult(process.ExitCode, await stdout, await stderr);
    }

    /// <summary>bash: Git Bash on Windows (never the WSL launcher in System32), /bin/bash elsewhere.</summary>
    private static readonly Lazy<string> BashExecutable = new(() =>
    {
        if (!OperatingSystem.IsWindows())
        {
            return "/bin/bash";
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string[] candidates = [Environment.GetEnvironmentVariable("LP_GIT_BASH") ?? string.Empty, Path.Combine(programFiles, "Git", "bin", "bash.exe")];
        return candidates.FirstOrDefault(File.Exists)
            ?? throw new InvalidOperationException("Git Bash was not found (set LP_GIT_BASH to bash.exe of Git for Windows).");
    });

    private sealed record ScriptResult(int Exit, string Stdout, string Stderr);
}

/// <summary>
/// A disposable PostgreSQL 18.6 source (published on loopback only): database <see cref="SourceDatabase"/> with every
/// EF Core migration and marker rows, and database <see cref="DriftDatabase"/> with a small test-only schema.
/// </summary>
public sealed class BackupSourceFixture : IAsyncLifetime
{
    public const string SourceDatabase = "lp_backup_source";
    public const string DriftDatabase = "lp_backup_drift";
    public const string Marker = "G3-SECRET-KEY-XML-MARKER-4f1c";
    public const string KeyNameMarker = "G3-SECRET-KEY-NAME-MARKER-9b2e";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder(ContainersApiFactory.PostgresImage)
        .WithDatabase(SourceDatabase)
        .WithCreateParameterModifier(ContainersApiFactory.PublishOnLoopbackOnly)
        .Build();

    public string ContainerId => _postgres.Id;

    public TestDatabase Database { get; private set; } = null!;

    public TestDatabase Drift { get; private set; } = null!;

    public string ConnectionStringFor(string database) =>
        new Npgsql.NpgsqlConnectionStringBuilder(_postgres.GetConnectionString()) { Database = database }.ConnectionString;

    /// <summary>A new, empty database in the disposable source container, for one test's own schema.</summary>
    public TestDatabase CreateDatabase(string name)
    {
        Database.Execute($"CREATE DATABASE {name}");
        return new TestDatabase(ConnectionStringFor(name));
    }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        var connectionString = _postgres.GetConnectionString();
        await ContainersApiFactory.MigrateAsync(connectionString);
        Database = new TestDatabase(connectionString);
        Database.Execute($"INSERT INTO platform.data_protection_keys (friendly_name, xml) VALUES ('{KeyNameMarker}', '<key>{Marker}</key>')");
        Database.Execute($"CREATE DATABASE {DriftDatabase}");
        Drift = new TestDatabase(ConnectionStringFor(DriftDatabase));
        Drift.Execute("CREATE SCHEMA probe; CREATE TABLE probe.items (id integer PRIMARY KEY, label text NOT NULL); INSERT INTO probe.items VALUES (1, 'one'), (2, 'two')");
    }

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();
}

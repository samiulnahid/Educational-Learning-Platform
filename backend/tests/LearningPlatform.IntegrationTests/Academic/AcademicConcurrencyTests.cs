using System.Net;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Npgsql;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Academic;

/// <summary>Own container: these tests hold row locks and run parallel writes.</summary>
public sealed class AcademicConcurrencyApiFactory : ContainersApiFactory;

/// <summary>
/// L1.2b (review M1 and L1): the class lock under real concurrency, against a DISPOSABLE database. Waiting is detected
/// deterministically from <c>pg_stat_activity</c> (a backend waiting on a lock), with bounded timeouts, never from
/// arbitrary sleeps alone.
/// </summary>
public sealed class AcademicConcurrencyTests(AcademicConcurrencyApiFactory factory) : IClassFixture<AcademicConcurrencyApiFactory>
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);
    private static readonly Guid Class11 = AcademicReferenceData.ClassId(11);

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    [Fact]
    public async Task HeldClassLock_MakesSubjectAndChapterWritesOfThatClassWait_OtherClassesAreNotBlocked()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var subject = _api.InsertSubject(Class6, "BAN");

        await using var blocker = await OpenAsync();
        await using var transaction = await blocker.BeginTransactionAsync();
        await ExecuteAsync(blocker, transaction, TestAdvisoryLocks.Class(Class6));

        var waitingSubject = _api.SendAsync(HttpMethod.Post, $"/api/v1/academic/classes/{Class6}/subjects", admin, NewSubject("ENG"));
        await _api.WaitForLockWaiterAsync("academic.classes", Timeout, minimum: 1);
        var waitingChapter = _api.SendAsync(HttpMethod.Post, $"/api/v1/academic/subjects/{subject}/chapters", admin, NewNode("অধ্যায়"));

        // Review L1 (L1.2b.1): the chapter request itself reached PostgreSQL and waits for the class lock: two backends
        // now wait on the class row (no other request is in flight yet).
        await _api.WaitForLockWaiterAsync("academic.classes", Timeout, minimum: 2);

        // Another class has its own lock and is not blocked.
        using (var other = await _api.SendAsync(HttpMethod.Post, $"/api/v1/academic/classes/{Class9}/subjects", admin, NewSubject("PHY")).WaitAsync(Timeout))
        {
            Assert.Equal(HttpStatusCode.Created, other.StatusCode);
        }

        Assert.False(waitingSubject.IsCompleted, "A subject write must wait for the class lock.");
        Assert.False(waitingChapter.IsCompleted, "A chapter write must wait for the class lock.");
        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM academic.subjects WHERE class_id = '{Class6}' AND code = 'ENG'"));

        await transaction.CommitAsync();
        using var subjectResponse = await waitingSubject.WaitAsync(Timeout);
        using var chapterResponse = await waitingChapter.WaitAsync(Timeout);
        Assert.Equal((HttpStatusCode.Created, HttpStatusCode.Created), (subjectResponse.StatusCode, chapterResponse.StatusCode));
    }

    /// <summary>
    /// Review L1: the academic lock does not block an insert that only references the class by foreign key. The academic
    /// lock is now a transaction-scoped advisory lock (M1, D2); the two row-lock modes stay as the record of the earlier
    /// decision: <c>FOR NO KEY UPDATE</c> (the L1.2b lock) did not block it either, while <c>FOR UPDATE</c> (the lock before
    /// it) would. The insert runs with a short lock timeout.
    /// </summary>
    [Theory]
    [InlineData("ADVISORY", false)]
    [InlineData("FOR NO KEY UPDATE", false)]
    [InlineData("FOR UPDATE", true)]
    public async Task ForeignKeyInserts_AreNotBlockedByTheAcademicLockMode(string lockClause, bool blocked)
    {
        _api.Reset();
        await using var holder = await OpenAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await ExecuteAsync(holder, holding, lockClause == "ADVISORY"
            ? TestAdvisoryLocks.Class(Class6)
            : $"SELECT id FROM academic.classes WHERE id = '{Class6}' {lockClause}");

        await using var inserter = await OpenAsync();
        await using var inserting = await inserter.BeginTransactionAsync();
        await ExecuteAsync(inserter, inserting, "SET LOCAL lock_timeout = '2s'");
        var insert = $"INSERT INTO academic.subjects (id, edition_id, class_id, code, display_order, created_at) VALUES ('{Guid.NewGuid()}', '{Edition}', '{Class6}', 'FK', 1, now())";

        if (blocked)
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(inserter, inserting, insert));
            Assert.Equal(PostgresErrorCodes.LockNotAvailable, error.SqlState);
        }
        else
        {
            await ExecuteAsync(inserter, inserting, insert);
        }

        await inserting.RollbackAsync();
        await holding.RollbackAsync();
    }

    /// <summary>
    /// Review L2 (L1.2b.1), through the REAL repository path: an open transaction that inserted a row referencing the
    /// class by foreign key holds <c>KEY SHARE</c> on the class row. The API's academic lock (an advisory lock since M1, D2;
    /// <c>FOR NO KEY UPDATE</c> before) does not conflict with it, so subject and chapter writes of that class complete
    /// while it stays open (with the former <c>FOR UPDATE</c> they would wait; the literal-SQL theory above shows that
    /// conflict).
    /// </summary>
    [Fact]
    public async Task OpenForeignKeyInsert_HoldingKeyShare_DoesNotBlockTheApiAcademicLock()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var subject = _api.InsertSubject(Class6, "KEY");

        await using var holder = await OpenAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await ExecuteAsync(holder, holding,
            $"INSERT INTO academic.subjects (id, edition_id, class_id, code, display_order, created_at) VALUES ('{Guid.NewGuid()}', '{Edition}', '{Class6}', 'HOLD', 50, now())");

        // Control: the open insert really holds KEY SHARE on the class row: FOR UPDATE (the former lock) cannot get it.
        await using (var probe = await OpenAsync())
        await using (var probing = await probe.BeginTransactionAsync())
        {
            await ExecuteAsync(probe, probing, "SET LOCAL lock_timeout = '1s'");
            var refused = await Assert.ThrowsAsync<PostgresException>(() =>
                ExecuteAsync(probe, probing, $"SELECT id FROM academic.classes WHERE id = '{Class6}' FOR UPDATE"));
            Assert.Equal(PostgresErrorCodes.LockNotAvailable, refused.SqlState);
        }

        using (var created = await _api.SendAsync(HttpMethod.Post, $"/api/v1/academic/classes/{Class6}/subjects", admin, NewSubject("FREE")).WaitAsync(Timeout))
        {
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        using (var chapter = await _api.SendAsync(HttpMethod.Post, $"/api/v1/academic/subjects/{subject}/chapters", admin, NewNode("অধ্যায়")).WaitAsync(Timeout))
        {
            Assert.Equal(HttpStatusCode.Created, chapter.StatusCode);
        }

        // The foreign-key transaction was never blocked either and can still commit.
        await ExecuteAsync(holder, holding, "SELECT 1");
        await holding.RollbackAsync();
    }

    [Fact]
    public async Task ParallelCreates_WithTheSameCode_GiveExactlyOneSubject()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ =>
            Task.Run(() => _api.SendAsync(HttpMethod.Post, $"/api/v1/academic/classes/{Class6}/subjects", admin, NewSubject("SAME")))));
        var statuses = responses.Select(response => response.StatusCode).ToArray();
        foreach (var response in responses)
        {
            response.Dispose();
        }

        Assert.Equal(1, statuses.Count(status => status == HttpStatusCode.Created));
        Assert.Equal(5, statuses.Count(status => status == HttpStatusCode.Conflict));
        Assert.Equal("1", _api.Db.Single($"SELECT count(*) FROM academic.subjects WHERE class_id = '{Class6}' AND code = 'SAME'"));
    }

    [Fact]
    public async Task ParallelCreates_NearTheLimit_NeverExceed100_ForSubjectsAndChapters()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        _api.Db.Execute($"INSERT INTO academic.subjects (id, edition_id, class_id, code, display_order, created_at) " +
            $"SELECT gen_random_uuid(), '{Edition}', '{Class11}', 'S' || n, n, now() FROM generate_series(1, 97) AS n");
        var subject = _api.InsertSubject(Class6, "MATH");
        _api.Db.Execute($"INSERT INTO academic.chapters (id, subject_id, display_order, created_at) SELECT gen_random_uuid(), '{subject}', n, now() FROM generate_series(1, 97) AS n");

        var subjects = await Task.WhenAll(Enumerable.Range(0, 6).Select(i =>
            Task.Run(() => _api.SendAsync(HttpMethod.Post, $"/api/v1/academic/classes/{Class11}/subjects", admin, NewSubject($"NEW{i}")))));
        var chapters = await Task.WhenAll(Enumerable.Range(0, 6).Select(i =>
            Task.Run(() => _api.SendAsync(HttpMethod.Post, $"/api/v1/academic/subjects/{subject}/chapters", admin, NewNode($"অধ্যায় {i}")))));

        foreach (var set in new[] { subjects, chapters })
        {
            Assert.Equal(3, set.Count(response => response.StatusCode == HttpStatusCode.Created));
            Assert.Equal(3, set.Count(response => response.StatusCode == HttpStatusCode.UnprocessableEntity));
            foreach (var response in set)
            {
                response.Dispose();
            }
        }

        Assert.Equal("100", _api.Db.Single($"SELECT count(*) FROM academic.subjects WHERE class_id = '{Class11}' AND NOT is_deleted"));
        Assert.Equal("100", _api.Db.Single($"SELECT count(*) FROM academic.chapters WHERE subject_id = '{subject}' AND NOT is_deleted"));
        Assert.Equal("98,99,100", _api.Db.Single($"SELECT string_agg(display_order::text, ',' ORDER BY display_order) FROM academic.chapters WHERE subject_id = '{subject}' AND display_order > 97"));
    }

    [Fact]
    public async Task ParallelReorders_OneWins_PositionsStayContiguous()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        for (var i = 1; i <= 5; i++)
        {
            await _api.CreateSubjectAsync(admin, Class9, NewSubject($"S{i}"));
        }

        var current = (await ReadAsync<PagedResponse<AcademicNodeSummaryResponse>>(
            await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/classes/{Class9}/subjects", admin))).Items;
        var orders = Enumerable.Range(1, 6)
            .Select(shift => current.Skip(shift % 5).Concat(current.Take(shift % 5)).Reverse().ToArray())
            .Select(order => new ReorderSubjectsRequest(Edition, order.Select(item => new AcademicReorderItem(item.Id, item.Version)).ToArray()))
            .ToArray();

        var responses = await Task.WhenAll(orders.Select(order =>
            Task.Run(() => _api.SendAsync(HttpMethod.Put, $"/api/v1/academic/classes/{Class9}/subjects/order", admin, order))));
        var statuses = responses.Select(response => response.StatusCode).ToArray();
        foreach (var response in responses)
        {
            response.Dispose();
        }

        Assert.Equal(1, statuses.Count(status => status == HttpStatusCode.OK));
        Assert.Equal(5, statuses.Count(status => status == HttpStatusCode.Conflict));
        Assert.Equal("1,2,3,4,5", _api.Db.Single($"SELECT string_agg(display_order::text, ',' ORDER BY display_order) FROM academic.subjects WHERE class_id = '{Class9}'"));

        var winner = orders[Array.IndexOf(statuses, HttpStatusCode.OK)];
        Assert.Equal(winner.Items.Select(item => item.Id.ToString()), _api.Db.Column($"SELECT id::text FROM academic.subjects WHERE class_id = '{Class9}' ORDER BY display_order"));
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync();
    }
}

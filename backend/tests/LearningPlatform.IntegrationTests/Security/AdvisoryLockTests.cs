using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.Roles;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own containers (these tests hold locks), the API connecting as lp_api.</summary>
public sealed class AdvisoryLockApiFactory : LeastPrivilegeApiFactory;

/// <summary>
/// M1 (decision D2): the role and class serialization locks are transaction-scoped advisory locks, taken by the real
/// production code paths (resolved from the API host, connected as lp_api, which has no UPDATE on identity.roles or
/// academic.classes). Proven here: every path that must serialize derives the same key (they wait for a lock written out
/// independently in <see cref="TestAdvisoryLocks"/>); different resources and different scopes never block each other;
/// the lock is held until the transaction ends and released by a rollback as by a commit; it can only be taken inside a
/// transaction. Waiting is detected from pg_locks (an ungranted advisory lock with that exact key), with bounded
/// timeouts.
/// </summary>
public sealed class AdvisoryLockTests(AdvisoryLockApiFactory factory) : IClassFixture<AdvisoryLockApiFactory>
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class7 = AcademicReferenceData.ClassId(7);

    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    public static TheoryData<string> SuperAdminRolePaths => new()
    {
        "UserAccountService.LockAndCheckSuperAdminExistsAsync",          // the SuperAdmin bootstrap
        "UserAccountService.LockAndCountOtherActiveSuperAdminsAsync",    // the last-active-SuperAdmin guard
        "RolePermissionRepository.LockRoleAsync(SuperAdmin)",            // a role's permission mapping
    };

    [Theory]
    [MemberData(nameof(SuperAdminRolePaths))]
    public async Task EverySuperAdminRolePath_WaitsForTheSameKey_ThenProceedsWhenItIsReleased(string path)
    {
        await using var holder = await OpenLpApiAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await ExecuteAsync(holder, holding, TestAdvisoryLocks.Role(SystemRoles.SuperAdminId));

        var waiting = InTransactionAsync<bool>(async services =>
        {
            switch (path)
            {
                case "UserAccountService.LockAndCheckSuperAdminExistsAsync":
                    await services.GetRequiredService<IUserAccountService>().LockAndCheckSuperAdminExistsAsync();
                    break;
                case "UserAccountService.LockAndCountOtherActiveSuperAdminsAsync":
                    await services.GetRequiredService<IUserAccountService>().LockAndCountOtherActiveSuperAdminsAsync(Guid.NewGuid());
                    break;
                default:
                    await services.GetRequiredService<IRolePermissionRepository>().LockRoleAsync(SystemRoles.SuperAdminId);
                    break;
            }

            return true;
        });

        await WaitForWaiterAsync("identity.roles", SystemRoles.SuperAdminId);
        Assert.False(waiting.IsCompleted, $"{path} did not wait for the SuperAdmin role lock");

        await holding.CommitAsync();
        await waiting.WaitAsync(Timeout);
        Assert.Equal("0", AdvisoryLockCount());
    }

    [Fact]
    public async Task TheClassLock_OfTheRepositoryAndOfTheContentAnchors_SharesOneKey_PerClass()
    {
        await using var holder = await OpenLpApiAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await ExecuteAsync(holder, holding, TestAdvisoryLocks.Class(Class6));

        var academic = InTransactionAsync(services => services.GetRequiredService<IAcademicNodeRepository>().LockClassAsync(Class6));
        var content = InTransactionAsync(services => services.GetRequiredService<IAcademicAnchors>().LockClassAsync(Class6));
        await WaitForWaiterAsync("academic.classes", Class6, minimum: 2);

        // Another class has its own lock.
        Assert.True(await InTransactionAsync(services => services.GetRequiredService<IAcademicNodeRepository>().LockClassAsync(Class7)).WaitAsync(Timeout));
        Assert.False(academic.IsCompleted || content.IsCompleted, "a class lock did not wait for the held one");

        await holding.CommitAsync();
        Assert.True(await academic.WaitAsync(Timeout));
        Assert.True(await content.WaitAsync(Timeout));
    }

    [Fact]
    public async Task DifferentRoles_AndTheSameIdInAnotherScope_NeverBlock()
    {
        await using var holder = await OpenLpApiAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await ExecuteAsync(holder, holding, TestAdvisoryLocks.Role(SystemRoles.SuperAdminId));
        // The class scope with the SuperAdmin role's id too: the scopes are distinct key prefixes.
        await ExecuteAsync(holder, holding, TestAdvisoryLocks.Class(SystemRoles.AcademicAdminId));

        Assert.True(await InTransactionAsync(services =>
            services.GetRequiredService<IRolePermissionRepository>().LockRoleAsync(SystemRoles.AcademicAdminId)).WaitAsync(Timeout));
        // Not a class: false, but the lock call itself returns at once.
        Assert.False(await InTransactionAsync(services =>
            services.GetRequiredService<IAcademicNodeRepository>().LockClassAsync(SystemRoles.SuperAdminId)).WaitAsync(Timeout));

        Assert.Equal("False", _db.Single($"""
            SELECT {TestAdvisoryLocks.Key("identity.roles", SystemRoles.SuperAdminId)} = {TestAdvisoryLocks.Key("academic.classes", SystemRoles.SuperAdminId)}
            """));
        await holding.RollbackAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheLock_IsHeldUntilTheTransactionEnds_AndReleasedByARollbackAsByACommit(bool commit)
    {
        var heldInside = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = InTransactionAsync(async services =>
        {
            Assert.True(await services.GetRequiredService<IAcademicNodeRepository>().LockClassAsync(Class6));
            heldInside.SetResult(TryLock("academic.classes", Class6));
            if (!commit)
            {
                throw new InvalidOperationException("m1: roll back");
            }

            return true;
        });

        Assert.Equal("False", await heldInside.Task.WaitAsync(Timeout));
        if (commit)
        {
            await run.WaitAsync(Timeout);
        }
        else
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(Timeout));
        }

        Assert.Equal("True", TryLock("academic.classes", Class6));
        Assert.Equal("0", AdvisoryLockCount());
    }

    [Fact]
    public async Task TheLock_CannotBeTakenOutsideATransaction()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<IAcademicNodeRepository>().LockClassAsync(Class6));
        await Assert.ThrowsAnyAsync<InvalidOperationException>(() =>
            scope.ServiceProvider.GetRequiredService<IRolePermissionRepository>().LockRoleAsync(SystemRoles.SuperAdminId));
        Assert.Equal("0", AdvisoryLockCount());
    }

    [Fact]
    public async Task LpApi_CannotTakeTheFormerRowLocks()
    {
        await using var connection = await OpenLpApiAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var sql in new[]
                 {
                     $"SELECT id FROM identity.roles WHERE id = '{SystemRoles.SuperAdminId}' FOR UPDATE",
                     $"SELECT id FROM academic.classes WHERE id = '{Class6}' FOR NO KEY UPDATE",
                 })
        {
            await using var savepoint = new NpgsqlCommand("SAVEPOINT probe", connection, transaction);
            await savepoint.ExecuteNonQueryAsync();
            var failure = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(connection, transaction, sql));
            Assert.Equal("42501", failure.SqlState);
            await using var back = new NpgsqlCommand("ROLLBACK TO SAVEPOINT probe", connection, transaction);
            await back.ExecuteNonQueryAsync();
        }
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Runs <paramref name="operation"/> in the API's own transaction runner (its own scope, as lp_api).</summary>
    private Task<T> InTransactionAsync<T>(Func<IServiceProvider, Task<T>> operation) => Task.Run(async () =>
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var transactions = scope.ServiceProvider.GetRequiredService<ITransactionRunner>();
        return await transactions.ExecuteAsync(_ => operation(scope.ServiceProvider), CancellationToken.None);
    });

    private async Task<NpgsqlConnection> OpenLpApiAsync()
    {
        var connection = new NpgsqlConnection(factory.ApiProbeConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Whether another session could take the lock now (it is released at once if so).</summary>
    private string TryLock(string scope, Guid id) => _db.Single($"SELECT pg_try_advisory_xact_lock({TestAdvisoryLocks.Key(scope, id)})");

    private string AdvisoryLockCount() => _db.Single("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory'");

    /// <summary>Waits until <paramref name="minimum"/> sessions wait for exactly this advisory key.</summary>
    private async Task WaitForWaiterAsync(string scope, Guid id, int minimum = 1)
    {
        var sql = $"""
            SELECT count(*) FROM pg_locks
             WHERE locktype = 'advisory' AND NOT granted AND objsubid = 1
               AND ((classid::bigint << 32) | objid::bigint) = {TestAdvisoryLocks.Key(scope, id)}
            """;
        var deadline = DateTime.UtcNow + Timeout;
        while (int.Parse(_db.Single(sql), System.Globalization.CultureInfo.InvariantCulture) < minimum)
        {
            Assert.True(DateTime.UtcNow < deadline, $"no session waited for the {scope} lock of {id}");
            await Task.Delay(50);
        }
    }
}

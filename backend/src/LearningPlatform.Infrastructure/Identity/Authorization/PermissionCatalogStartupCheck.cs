using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace LearningPlatform.Infrastructure.Identity.Authorization;

/// <summary>
/// Startup check (S2.1b, approved R5): the code catalog (<see cref="Permissions.Catalog"/>) and
/// <c>identity.permissions</c> must match in ids, codes, groups, descriptions and delegability.
/// <list type="bullet">
/// <item>Database reachable but the table is missing or differs: startup fails with
/// <see cref="PermissionCatalogMismatchException"/>. The message names permission codes and field names only.</item>
/// <item>Database unreachable: a warning is logged and startup continues, as the API already does for the
/// localization settings; every authenticated request then fails closed (<c>503</c>) until the database is back.</item>
/// </list>
/// Runs as a hosted service, so neither the bootstrap command mode nor the EF tools run it (migrations can always
/// be applied).
/// </summary>
internal sealed partial class PermissionCatalogStartupCheck(
    IServiceScopeFactory scopes,
    ILogger<PermissionCatalogStartupCheck> logger) : IHostedService
{
    private const string UndefinedTable = "42P01";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<string> differences;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            differences = Compare(await db.Set<Permission>().AsNoTracking().ToListAsync(cancellationToken));
        }
        catch (PostgresException ex) when (ex.SqlState == UndefinedTable)
        {
            throw new PermissionCatalogMismatchException(
                "The permission catalog table identity.permissions does not exist. Apply the database migrations " +
                "(migration Identity_RolePermissions, e.g. 'npm run db:migrate') before starting the API.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogNotVerified(logger, ex.GetType().Name);
            return;
        }

        if (differences.Count > 0)
        {
            throw new PermissionCatalogMismatchException(
                "The permission catalog in the database does not match the application's catalog: " +
                string.Join("; ", differences) + ". Apply the matching database migrations before starting the API.");
        }

        LogVerified(logger, Permissions.Catalog.Count);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>The differences between the code catalog and the stored rows; empty when they match.</summary>
    internal static IReadOnlyList<string> Compare(IReadOnlyCollection<Permission> stored)
    {
        var differences = new List<string>();
        var byId = stored.ToDictionary(permission => permission.Id);
        foreach (var entry in Permissions.Catalog)
        {
            if (!byId.Remove(entry.Id, out var row))
            {
                differences.Add($"{entry.Code}: missing");
                continue;
            }

            var fields = new List<string>();
            if (!string.Equals(row.Code, entry.Code, StringComparison.Ordinal))
            {
                fields.Add("code");
            }

            if (!string.Equals(row.Group, entry.Group, StringComparison.Ordinal))
            {
                fields.Add("group");
            }

            if (!string.Equals(row.Description, entry.Description, StringComparison.Ordinal))
            {
                fields.Add("description");
            }

            if (row.IsDelegable != entry.IsDelegable)
            {
                fields.Add("delegability");
            }

            if (fields.Count > 0)
            {
                differences.Add($"{entry.Code}: {string.Join(", ", fields)} differ");
            }
        }

        differences.AddRange(byId.Values.OrderBy(row => row.Code, StringComparer.Ordinal).Select(row => $"{row.Code}: not in the application's catalog"));
        return differences;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Permission catalog verified: {Count} permissions match the database")]
    private static partial void LogVerified(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Permission catalog could not be verified at startup ({ExceptionType}); authenticated requests fail closed until the database is reachable")]
    private static partial void LogNotVerified(ILogger logger, string exceptionType);
}

/// <summary>The stored permission catalog is missing or differs from the code catalog (R5). Stops startup.</summary>
public sealed class PermissionCatalogMismatchException(string message) : InvalidOperationException(message);

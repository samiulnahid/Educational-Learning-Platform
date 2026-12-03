using LearningPlatform.Application.Notification.Dispatch;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.Infrastructure.Notification;

/// <summary>
/// Runs one dispatch cycle in its own DI scope (G1 S4a): a fresh <c>AppDbContext</c>, transaction runner and handler per
/// cycle, disposed when the cycle ends, so nothing (no tracked entity, connection or cached state) carries over between
/// cycles. Registered in the Worker only (<see cref="Hosting.WorkerHost"/>); nothing schedules it yet (slice S4b).
/// Overlapping calls stay safe through the database claims and leases (G1-12).
/// </summary>
public sealed class OutboxDispatchCycleRunner(IServiceScopeFactory scopes)
{
    public async Task<OutboxDispatchCycleResult> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DispatchDueMessagesHandler>().DispatchAsync(cancellationToken);
    }
}

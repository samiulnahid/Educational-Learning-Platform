using System.Collections.Concurrent;
using LearningPlatform.Application.Common.Email;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// Test-only <see cref="IEmailSender"/> for the G1 S2 dispatcher tests: it captures every message the provider
/// "accepts", counts every call (accepted or not), and runs an optional <see cref="Behavior"/> first, which can fail
/// (a provider outage), hang while ignoring cancellation (a provider that never answers) or act at the moment of the
/// send (for example cancel the cycle or read the database). Never registered outside the test hosts.
/// </summary>
public sealed class GatedEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _messages = new();
    private int _calls;

    public bool CanDeliver { get; set; } = true;

    /// <summary>The messages the provider accepted, oldest first.</summary>
    public IReadOnlyList<EmailMessage> Messages => [.. _messages];

    /// <summary>Every call, accepted or not.</summary>
    public int Calls => Volatile.Read(ref _calls);

    /// <summary>Runs before the message is accepted; an exception or a task that never ends means "not accepted".</summary>
    public Func<EmailMessage, CancellationToken, Task>? Behavior { get; set; }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        Interlocked.Increment(ref _calls);
        if (!CanDeliver)
        {
            throw new EmailDeliveryUnavailableException();
        }

        var behavior = Behavior;
        if (behavior is null)
        {
            _messages.Enqueue(message);
            return Task.CompletedTask;
        }

        return RunAsync(behavior, message, cancellationToken);
    }

    public void Reset()
    {
        _messages.Clear();
        Interlocked.Exchange(ref _calls, 0);
        CanDeliver = true;
        Behavior = null;
    }

    private async Task RunAsync(Func<EmailMessage, CancellationToken, Task> behavior, EmailMessage message, CancellationToken cancellationToken)
    {
        await behavior(message, cancellationToken);
        _messages.Enqueue(message);
    }
}

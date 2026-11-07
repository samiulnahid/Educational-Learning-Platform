using System.Collections.Concurrent;
using LearningPlatform.Application.Common.Email;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// Test-only <see cref="IEmailSender"/> (S1.4c): keeps every message in memory instead of sending it, so
/// tests can read the rendered email and its link. Never registered outside the test hosts.
/// </summary>
public sealed class CapturingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _messages = new();

    public bool CanDeliver => true;

    public IReadOnlyList<EmailMessage> Messages => [.. _messages];

    /// <summary>When set, every send throws it (a provider outage), and nothing is captured.</summary>
    public Exception? Failure { get; set; }

    /// <summary>When set, runs for every message before it is captured (e.g. to observe the database at send time).</summary>
    public Action<EmailMessage>? OnSend { get; set; }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (Failure is not null)
        {
            throw Failure;
        }

        OnSend?.Invoke(message);
        _messages.Enqueue(message);
        return Task.CompletedTask;
    }

    public void Clear() => _messages.Clear();

    /// <summary>The one message sent to an address (fails when there is not exactly one).</summary>
    public EmailMessage SingleTo(string address) => Assert.Single(_messages, message => message.ToAddress == address);

    /// <summary>Every message sent to an address, oldest first.</summary>
    public IReadOnlyList<EmailMessage> To(string address) => [.. _messages.Where(message => message.ToAddress == address)];
}

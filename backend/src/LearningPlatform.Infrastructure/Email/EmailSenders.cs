using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Common.Privacy;
using Microsoft.Extensions.Logging;

namespace LearningPlatform.Infrastructure.Email;

/// <summary>
/// Development only (decision D6, enforced at startup): writes the message, including its actionable
/// one-time link, to the server log instead of sending it. The recipient is masked. This is the only
/// component that logs account links; it never runs outside Development and never returns anything to clients.
/// </summary>
internal sealed partial class DevelopmentEmailSender(ILogger<DevelopmentEmailSender> logger) : IEmailSender
{
    public bool CanDeliver => true;

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        LogDevelopmentEmail(logger, EmailMask.Mask(message.ToAddress), message.Subject, message.TextBody);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Development email (not sent) to {Recipient}: {Subject}\n{Body}")]
    private static partial void LogDevelopmentEmail(ILogger logger, string recipient, string subject, string body);
}

/// <summary>
/// No email provider is configured. Never pretends: <see cref="CanDeliver"/> is <c>false</c> and every send
/// throws <see cref="EmailDeliveryUnavailableException"/>.
/// </summary>
internal sealed class DisabledEmailSender : IEmailSender
{
    public bool CanDeliver => false;

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default) =>
        throw new EmailDeliveryUnavailableException();
}

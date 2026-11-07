using System.Text;
using LearningPlatform.Application.Common.Privacy;

namespace LearningPlatform.Application.Common.Email;

/// <summary>
/// Sends one email (decision D6). Implementations: the Development sender (logs the message server-side,
/// Development only) and the disabled sender (no provider configured). A production provider and an
/// outbox are deferred. Callers send only after the transaction that created the email's data committed.
/// </summary>
public interface IEmailSender
{
    /// <summary>
    /// Whether email can be delivered at all. When <c>false</c>, <see cref="SendAsync"/> throws
    /// <see cref="EmailDeliveryUnavailableException"/>; use cases check this first and answer
    /// "unavailable" instead of creating tokens that could never be delivered.
    /// </summary>
    bool CanDeliver { get; }

    Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default);
}

/// <summary>
/// An email with a plain-text and an HTML body. Bodies may contain one-time links, so
/// <see cref="ToString"/> shows only the masked recipient and the subject.
/// </summary>
public sealed record EmailMessage(string ToAddress, string? ToName, string Subject, string TextBody, string HtmlBody)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("To = ").Append(EmailMask.Mask(ToAddress)).Append(", Subject = ").Append(Subject)
            .Append(", TextBody = [redacted], HtmlBody = [redacted]");
        return true;
    }
}

/// <summary>Email delivery is not configured: the message was not sent (never silently dropped).</summary>
public sealed class EmailDeliveryUnavailableException()
    : InvalidOperationException("Email delivery is not configured (Email:Delivery), so the message was not sent.");

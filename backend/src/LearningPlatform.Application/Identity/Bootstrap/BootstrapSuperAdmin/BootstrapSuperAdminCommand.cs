using System.Text;
using LearningPlatform.Application.Common.Privacy;

namespace LearningPlatform.Application.Identity.Bootstrap.BootstrapSuperAdmin;

/// <summary>
/// Creates the first SuperAdmin (decision D9). The values come from configuration
/// (<c>Bootstrap:SuperAdmin:*</c>: user secrets or environment variables), never from code.
/// </summary>
public sealed record BootstrapSuperAdminCommand(string Email, string FullName, string Password, string? PreferredLanguage)
{
    /// <summary>
    /// Records print all their members by default. The password is never printed, and the email
    /// is masked, so the command is safe in logs and exception messages.
    /// </summary>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Email = ").Append(EmailMask.Mask(Email))
            .Append(", FullName = ").Append(FullName)
            .Append(", Password = [redacted]")
            .Append(", PreferredLanguage = ").Append(PreferredLanguage ?? "(platform default)");
        return true;
    }
}

namespace LearningPlatform.Contracts.Identity;

/// <summary>The account types an invitation can create (security-zone §3.3). S1: AcademicAdmin only.</summary>
public static class InvitationTypes
{
    public const string AcademicAdmin = "AcademicAdmin";

    /// <summary>Marketing (S3) and Student (S3/S4) are added with their modules; SuperAdmin is never invitable.</summary>
    public static IReadOnlyList<string> All { get; } = [AcademicAdmin];

    public static bool IsKnown(string? type) => type is not null && All.Contains(type, StringComparer.Ordinal);
}

/// <summary>Body of <c>POST /api/v1/users/invitations</c>.</summary>
/// <param name="Email">The invitee's email address (their sign-in identifier).</param>
/// <param name="FullName">The invitee's name, as shown in the invitation email.</param>
/// <param name="PreferredLanguage"><c>bn</c>, <c>en</c> or <c>null</c> (the platform default); also the email's language.</param>
/// <param name="Type">The account type (<see cref="InvitationTypes"/>). The server derives the role from it; a role is never accepted.</param>
public sealed record CreateInvitationRequest(string Email, string FullName, string? PreferredLanguage, string Type);

/// <summary>An invitation that was created or resent. Never contains the token or the link.</summary>
/// <param name="UserId">The invited account.</param>
/// <param name="Email">The invitee's email address.</param>
/// <param name="FullName">The invitee's name.</param>
/// <param name="Role">The role fixed at invitation time.</param>
/// <param name="PreferredLanguage">The invitee's language (<c>null</c>: the platform default).</param>
/// <param name="InvitationExpiresAt">When the current invitation link expires (UTC).</param>
/// <param name="EmailSent"><c>false</c> when the account and invitation were saved but the email could not be delivered (resend later).</param>
public sealed record InvitationResponse(
    Guid UserId,
    string Email,
    string FullName,
    string Role,
    string? PreferredLanguage,
    DateTimeOffset InvitationExpiresAt,
    bool EmailSent);

/// <summary>Body of <c>POST /api/v1/auth/accept-invitation</c>.</summary>
/// <param name="Token">The token from the invitation link (the URL fragment <c>#token=…</c>).</param>
/// <param name="Password">The account's password; checked against the password policy.</param>
public sealed record AcceptInvitationRequest(string Token, string Password);

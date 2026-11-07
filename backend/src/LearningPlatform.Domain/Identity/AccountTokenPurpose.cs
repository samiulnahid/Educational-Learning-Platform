namespace LearningPlatform.Domain.Identity;

/// <summary>What a one-time account token is for (security-zone §5.4). Stored as text.</summary>
public enum AccountTokenPurpose
{
    PasswordReset,

    /// <summary>Reserved: no S1 flow issues it (accepting an invitation confirms the email).</summary>
    EmailVerification,

    Invitation,
}

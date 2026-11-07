namespace LearningPlatform.Contracts.Identity;

/// <summary>Sign-in with email and password (decision D5). <see cref="ToString"/> never shows the password.</summary>
public sealed record LoginRequest(string Email, string Password)
{
    private bool PrintMembers(global::System.Text.StringBuilder builder)
    {
        builder.Append("Email = ").Append(Email).Append(", Password = [redacted]");
        return true;
    }
}

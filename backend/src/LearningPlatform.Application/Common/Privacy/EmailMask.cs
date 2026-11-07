namespace LearningPlatform.Application.Common.Privacy;

/// <summary>
/// Masks an email address for logs and console output (<c>a***@example.com</c>). Full addresses
/// are stored only where they identify an account (the account itself, its audit record).
/// </summary>
public static class EmailMask
{
    public static string Mask(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return "(none)";
        }

        var trimmed = email.Trim();
        var at = trimmed.LastIndexOf('@');
        return at <= 0 ? "***" : $"{trimmed[0]}***{trimmed[at..]}";
    }
}

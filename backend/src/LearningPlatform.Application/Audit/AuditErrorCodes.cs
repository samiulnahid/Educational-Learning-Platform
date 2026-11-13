namespace LearningPlatform.Application.Audit;

/// <summary>Stable error codes of the audit module (S2.3).</summary>
public static class AuditErrorCodes
{
    /// <summary>The cursor is malformed, tampered with, issued for other filters, or expired (400).</summary>
    public const string CursorInvalid = "audit.cursor_invalid";

    /// <summary>No audit event has this id (404).</summary>
    public const string LogNotFound = "audit.log.not_found";
}

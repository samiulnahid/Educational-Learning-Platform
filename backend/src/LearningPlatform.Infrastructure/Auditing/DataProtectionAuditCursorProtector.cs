using System.Security.Cryptography;
using LearningPlatform.Application.Audit.AuditLogs;
using Microsoft.AspNetCore.DataProtection;

namespace LearningPlatform.Infrastructure.Auditing;

/// <summary>
/// <see cref="IAuditCursorProtector"/> with ASP.NET Core Data Protection (S2.3): authenticated encryption under the
/// platform key ring (persisted in <c>platform.data_protection_keys</c>, encrypted with the configured certificate,
/// rotated automatically; previous keys still unprotect). No extra secret exists or is configured. The purpose
/// string isolates audit cursors from every other protected payload, so no other token is accepted as a cursor.
/// Any change to a cursor makes it unreadable (<c>400 audit.cursor_invalid</c>).
/// </summary>
internal sealed class DataProtectionAuditCursorProtector(IDataProtectionProvider provider) : IAuditCursorProtector
{
    public const string Purpose = "LearningPlatform.Audit.AuditLogCursor.v1";

    private readonly IDataProtector _protector = provider.CreateProtector(Purpose);

    public string Protect(string payload) => _protector.Protect(payload);

    public bool TryUnprotect(string cursor, out string payload)
    {
        try
        {
            payload = _protector.Unprotect(cursor);
            return true;
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            payload = string.Empty;
            return false;
        }
    }
}

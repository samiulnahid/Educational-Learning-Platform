namespace LearningPlatform.Domain.Content;

/// <summary>
/// The file types a content version may carry (OB-61, owner decision 2026-12-05: PDF, PNG, JPEG and WebP). The type is
/// always detected from the file's own bytes, never taken from the client. Stored as text.
/// </summary>
public enum ContentAssetKind
{
    Pdf,
    Png,
    Jpeg,
    Webp,
}

/// <summary>
/// A file attached to one content version (OB-61). Like the version's translations it changes only while the version
/// is a Draft (enforced by a database trigger too); it is never updated. The bytes live in private storage under
/// <see cref="StorageKey"/>, a server-generated key that never contains client input and is never returned by the API.
/// </summary>
public sealed class ContentAsset
{
    private ContentAsset()
    {
    }

    public Guid Id { get; private set; }

    public Guid VersionId { get; private set; }

    public ContentAssetKind Kind { get; private set; }

    /// <summary>The sanitized display name (no path, no control characters); used only for display and downloads.</summary>
    public string FileName { get; private set; } = null!;

    public long SizeBytes { get; private set; }

    /// <summary>The SHA-256 of the stored bytes (32 bytes).</summary>
    public byte[] Sha256 { get; private set; } = null!;

    public string StorageKey { get; private set; } = null!;

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}

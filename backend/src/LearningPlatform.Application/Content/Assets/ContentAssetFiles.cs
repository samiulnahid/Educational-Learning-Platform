using System.Globalization;
using System.Text;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Assets;

/// <summary>
/// The file rules of content assets (OB-61, owner decision 2026-12-05): PDF, PNG, JPEG and WebP up to 25 MB. A file is
/// accepted only when its name's extension and its actual leading bytes (the file signature) name the same type; the
/// client's MIME type is never read. Pure functions, no I/O.
/// </summary>
public static class ContentAssetFiles
{
    /// <summary>25 MB (25 × 1024 × 1024 bytes), inclusive.</summary>
    public const long MaxSizeBytes = 25L * 1024 * 1024;

    /// <summary>
    /// The most files one content version may hold (owner decision 2026-12-06). Enforced under the item lock on upload
    /// and when a new version copies its source's files.
    /// </summary>
    public const int MaxPerVersion = 20;

    /// <summary>The longest stored display name, in UTF-16 code units.</summary>
    public const int FileNameMaxLength = 200;

    /// <summary>The bytes needed to recognise every accepted signature (WebP needs 12).</summary>
    public const int SignatureLength = 12;

    private static readonly byte[] PdfSignature = "%PDF-"u8.ToArray();
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] RiffSignature = "RIFF"u8.ToArray();
    private static readonly byte[] WebpSignature = "WEBP"u8.ToArray();

    /// <summary>The type an extension names (case-insensitive), or <c>null</c> for any other extension.</summary>
    public static ContentAssetKind? KindFromExtension(string? fileName)
    {
        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        return extension switch
        {
            ".pdf" => ContentAssetKind.Pdf,
            ".png" => ContentAssetKind.Png,
            ".jpg" or ".jpeg" => ContentAssetKind.Jpeg,
            ".webp" => ContentAssetKind.Webp,
            _ => null,
        };
    }

    /// <summary>The type the leading bytes of a file prove, or <c>null</c> when they match no accepted signature.</summary>
    public static ContentAssetKind? KindFromSignature(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith(PdfSignature))
        {
            return ContentAssetKind.Pdf;
        }

        if (header.StartsWith(PngSignature))
        {
            return ContentAssetKind.Png;
        }

        if (header.StartsWith(JpegSignature))
        {
            return ContentAssetKind.Jpeg;
        }

        if (header.Length >= SignatureLength && header[..4].SequenceEqual(RiffSignature) && header[8..12].SequenceEqual(WebpSignature))
        {
            return ContentAssetKind.Webp;
        }

        return null;
    }

    /// <summary>The response media type of a stored type (from the detected type, never from the client).</summary>
    public static string MediaType(ContentAssetKind kind) => kind switch
    {
        ContentAssetKind.Pdf => "application/pdf",
        ContentAssetKind.Png => "image/png",
        ContentAssetKind.Jpeg => "image/jpeg",
        _ => "image/webp",
    };

    /// <summary>
    /// The display name kept for a file: the last path segment only (both separators), Unicode NFC, control and format
    /// characters and the characters Windows forbids replaced by <c>_</c>, surrounding spaces and dots trimmed, at most
    /// <see cref="FileNameMaxLength"/> characters with the extension kept. It is never used to build a storage path.
    /// <c>null</c> when nothing usable is left or the extension is not an accepted one.
    /// </summary>
    public static string? SanitizeFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var name = fileName;
        var lastSeparator = name.LastIndexOfAny(['/', '\\']);
        if (lastSeparator >= 0)
        {
            name = name[(lastSeparator + 1)..];
        }

        name = name.Normalize(NormalizationForm.FormC);
        var builder = new StringBuilder(name.Length);
        foreach (var rune in name.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            var unsafeCharacter = category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate
                or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned or UnicodeCategory.LineSeparator
                or UnicodeCategory.ParagraphSeparator
                || (rune.IsAscii && "<>:\"|?*".Contains((char)rune.Value, StringComparison.Ordinal));
            builder.Append(unsafeCharacter ? "_" : rune.ToString());
        }

        // Trailing dots and spaces first (Windows drops them, so "a.pdf." must not hide another extension), then the
        // extension, then leading and trailing dots and spaces of the stem (no hidden-file names).
        name = builder.ToString().Trim().TrimEnd('.').TrimEnd();
        if (KindFromExtension(name) is null)
        {
            return null;
        }

        var extension = Path.GetExtension(name);
        var stem = name[..^extension.Length].Trim().Trim('.').Trim();
        if (stem.Length == 0)
        {
            stem = "file";
        }

        var maxStem = FileNameMaxLength - extension.Length;
        if (stem.Length > maxStem)
        {
            stem = stem[..maxStem];
            if (char.IsHighSurrogate(stem[^1]))
            {
                stem = stem[..^1];
            }
        }

        return stem + extension.ToLowerInvariant();
    }
}

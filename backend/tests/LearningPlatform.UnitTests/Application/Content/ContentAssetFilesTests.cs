using System.Security.Cryptography;
using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Application.Content.Assets;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.UnitTests.Application.Content;

/// <summary>OB-61 file rules: signatures, extensions, display names, storage keys and the checking upload stream.</summary>
public sealed class ContentAssetFilesTests
{
    private static readonly byte[] PdfHeader = "%PDF-1.7\n"u8.ToArray();
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegHeader = [0xFF, 0xD8, 0xFF, 0xDB];
    private static readonly byte[] WebpHeader = [.. "RIFF"u8, 1, 2, 3, 4, .. "WEBP"u8];

    // ---------------------------------------------------------------- signatures and extensions

    public static TheoryData<byte[], ContentAssetKind?> Signatures => new()
    {
        { PdfHeader, ContentAssetKind.Pdf },
        { PngHeader, ContentAssetKind.Png },
        { JpegHeader, ContentAssetKind.Jpeg },
        { WebpHeader, ContentAssetKind.Webp },
        { [.. "RIFF"u8, 1, 2, 3, 4, .. "WAVE"u8], null },       // RIFF, but audio
        { [.. "RIFF"u8, 1, 2, 3, 4, .. "WEB"u8], null },        // WebP header cut short
        { [0x89, 0x50, 0x4E, 0x47], null },                     // PNG cut short
        { [0xFF, 0xD8], null },
        { "%PDF"u8.ToArray(), null },
        { "<svg xmlns=\"http://www.w3.org/2000/svg\">"u8.ToArray(), null },
        { "<html><script>"u8.ToArray(), null },
        { "MZ\u0090\0"u8.ToArray(), null },                     // a Windows executable
        { "GIF89a"u8.ToArray(), null },
        { [], null },
    };

    [Theory]
    [MemberData(nameof(Signatures))]
    public void KindFromSignature_RecognisesOnlyTheAcceptedTypes(byte[] header, ContentAssetKind? expected) =>
        Assert.Equal(expected, ContentAssetFiles.KindFromSignature(header));

    [Theory]
    [InlineData("a.pdf", ContentAssetKind.Pdf)]
    [InlineData("A.PDF", ContentAssetKind.Pdf)]
    [InlineData("a.png", ContentAssetKind.Png)]
    [InlineData("a.jpg", ContentAssetKind.Jpeg)]
    [InlineData("a.JPEG", ContentAssetKind.Jpeg)]
    [InlineData("a.webp", ContentAssetKind.Webp)]
    [InlineData("a.gif", null)]
    [InlineData("a.svg", null)]
    [InlineData("a.html", null)]
    [InlineData("a.pdf.exe", null)]
    [InlineData("a", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void KindFromExtension_MapsOnlyTheAcceptedExtensions(string? name, ContentAssetKind? expected) =>
        Assert.Equal(expected, ContentAssetFiles.KindFromExtension(name));

    [Fact]
    public void MediaType_ComesFromTheDetectedKind() =>
        Assert.Equal(
            ["application/pdf", "image/png", "image/jpeg", "image/webp"],
            Enum.GetValues<ContentAssetKind>().Select(ContentAssetFiles.MediaType));

    // ---------------------------------------------------------------- display names

    [Theory]
    [InlineData("notes.pdf", "notes.pdf")]
    [InlineData("../../etc/passwd.pdf", "passwd.pdf")]
    [InlineData("..\\..\\Windows\\System32\\evil.png", "evil.png")]
    [InlineData("C:\\Users\\me\\Desktop\\Photo.JPG", "Photo.jpg")]
    [InlineData("/absolute/path.webp", "path.webp")]
    [InlineData("  spaced name .pdf  ", "spaced name.pdf")]
    [InlineData("tab\there.pdf", "tab_here.pdf")]
    [InlineData("new\r\nline.pdf", "new__line.pdf")]
    [InlineData("nul\0byte.pdf", "nul_byte.pdf")]
    [InlineData("bidi\u202Efdp.png", "bidi_fdp.png")]                // right-to-left override (a disguised extension)
    [InlineData("zero\u200Bwidth.pdf", "zero_width.pdf")]
    [InlineData("a<b>c:d\"e|f?g*h.pdf", "a_b_c_d_e_f_g_h.pdf")]
    [InlineData(".pdf", "file.pdf")]
    [InlineData("....pdf", "file.pdf")]
    [InlineData("বাংলা নোট.pdf", "বাংলা নোট.pdf")]
    [InlineData("Cafe\u0301.pdf", "Caf\u00e9.pdf")]                   // normalised to NFC
    public void SanitizeFileName_KeepsOnlyASafeDisplayName(string input, string expected) =>
        Assert.Equal(expected, ContentAssetFiles.SanitizeFileName(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("..")]
    [InlineData("../")]
    [InlineData("folder/")]
    [InlineData("script.js")]
    [InlineData("report.pdf.exe")]
    public void SanitizeFileName_RefusesNamesWithoutAnAcceptedExtension(string? input) =>
        Assert.Null(ContentAssetFiles.SanitizeFileName(input));

    [Fact]
    public void SanitizeFileName_TruncatesTheStem_KeepsTheExtension_AndNeverSplitsASurrogatePair()
    {
        var longName = new string('a', 500) + ".pdf";
        var result = ContentAssetFiles.SanitizeFileName(longName)!;
        Assert.Equal(ContentAssetFiles.FileNameMaxLength, result.Length);
        Assert.EndsWith(".pdf", result, StringComparison.Ordinal);

        var emoji = string.Concat(Enumerable.Repeat("😀", 150)) + ".png";   // 300 UTF-16 units of surrogate pairs
        var trimmed = ContentAssetFiles.SanitizeFileName(emoji)!;
        Assert.True(trimmed.Length <= ContentAssetFiles.FileNameMaxLength);
        Assert.False(char.IsHighSurrogate(trimmed[^5]));
        Assert.Equal(trimmed, trimmed.Normalize());
        Assert.EndsWith(".png", trimmed, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- storage keys

    [Fact]
    public void StorageKeys_AreGeneratedInTheOnlyValidFormat()
    {
        var id = Guid.NewGuid();
        var key = StorageKeys.ContentAsset(id);
        Assert.Equal($"content-assets/{id:N}", key);
        Assert.True(StorageKeys.IsValid(key));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("content-assets/")]
    [InlineData("content-assets/../../etc/passwd")]
    [InlineData("content-assets/..\\..\\x")]
    [InlineData("content-assets/0123456789abcdef0123456789ABCDEF")]  // upper case
    [InlineData("content-assets/0123456789abcdef0123456789abcde")]   // 31 digits
    [InlineData("content-assets/0123456789abcdef0123456789abcdef0")] // 33 digits
    [InlineData("content-assets/0123456789abcdef0123456789abcdeg")]  // not hex
    [InlineData("content-assets/0123456789abcdef/123456789abcdef0")]
    [InlineData("/content-assets/0123456789abcdef0123456789abcdef")]
    [InlineData("other/0123456789abcdef0123456789abcdef")]
    [InlineData("0123456789abcdef0123456789abcdef")]
    public void StorageKeys_IsValid_RefusesEverythingElse(string? key) => Assert.False(StorageKeys.IsValid(key));

    // ---------------------------------------------------------------- the checking upload stream

    [Theory]
    [InlineData(ContentAssetKind.Pdf, 1)]
    [InlineData(ContentAssetKind.Png, 7)]
    [InlineData(ContentAssetKind.Jpeg, 100_000)]
    [InlineData(ContentAssetKind.Webp, 12)]
    public async Task UploadStream_PassesTheBytesThrough_AndHashesThem(ContentAssetKind kind, int extra)
    {
        var bytes = File(kind, Header(kind).Length + extra);
        await using var upload = new ContentUploadStream(new TrickleStream(bytes, chunk: 5), kind);
        var copy = await DrainAsync(upload);

        Assert.Equal(bytes, copy);
        Assert.Equal(bytes.Length, upload.Length64);
        Assert.Equal(SHA256.HashData(bytes), upload.Sha256);
    }

    [Fact]
    public async Task UploadStream_ExactlyTheLimit_IsAccepted()
    {
        var bytes = File(ContentAssetKind.Pdf, (int)ContentAssetFiles.MaxSizeBytes);
        await using var upload = new ContentUploadStream(new MemoryStream(bytes), ContentAssetKind.Pdf);
        Assert.Equal(ContentAssetFiles.MaxSizeBytes, (await DrainAsync(upload)).Length);
    }

    [Fact]
    public async Task UploadStream_OneByteOverTheLimit_IsRefused_WithoutReadingTheRest()
    {
        var inner = new CountingStream(File(ContentAssetKind.Pdf, (int)ContentAssetFiles.MaxSizeBytes + 4 * 1024 * 1024));
        await using var upload = new ContentUploadStream(inner, ContentAssetKind.Pdf);
        var rejected = await Assert.ThrowsAsync<ContentUploadRejectedException>(() => DrainAsync(upload));
        Assert.Equal(ContentUploadRejection.TooLarge, rejected.Reason);
        Assert.Equal(ContentAssetFiles.MaxSizeBytes + 1, inner.BytesRead);
    }

    [Fact]
    public async Task UploadStream_Empty_IsRefused()
    {
        await using var upload = new ContentUploadStream(new MemoryStream([]), ContentAssetKind.Pdf);
        Assert.Equal(ContentUploadRejection.Empty, (await Assert.ThrowsAsync<ContentUploadRejectedException>(() => DrainAsync(upload))).Reason);
    }

    [Theory]
    [InlineData(ContentAssetKind.Png, ContentAssetKind.Pdf)]
    [InlineData(ContentAssetKind.Pdf, ContentAssetKind.Jpeg)]
    [InlineData(ContentAssetKind.Jpeg, ContentAssetKind.Webp)]
    [InlineData(ContentAssetKind.Webp, ContentAssetKind.Png)]
    public async Task UploadStream_BytesOfAnotherType_AreRefused(ContentAssetKind actual, ContentAssetKind claimed)
    {
        await using var upload = new ContentUploadStream(new MemoryStream(File(actual, 1000)), claimed);
        Assert.Equal(ContentUploadRejection.TypeMismatch, (await Assert.ThrowsAsync<ContentUploadRejectedException>(() => DrainAsync(upload))).Reason);
    }

    [Fact]
    public async Task UploadStream_TheSignatureIsCheckedBeforeAnyByteIsReturned()
    {
        await using var upload = new ContentUploadStream(new MemoryStream("plain text that is no PDF"u8.ToArray()), ContentAssetKind.Pdf);
        await Assert.ThrowsAsync<ContentUploadRejectedException>(() => upload.ReadAsync(new byte[1]).AsTask());
        Assert.Equal(0, upload.Length64);
    }

    [Fact]
    public void UploadStream_SynchronousReads_AreNotSupported()
    {
        using var upload = new ContentUploadStream(new MemoryStream(PdfHeader), ContentAssetKind.Pdf);
        Assert.Throws<NotSupportedException>(() => upload.Read(new byte[10], 0, 10));
        Assert.False(upload.CanSeek);
        Assert.False(upload.CanWrite);
    }

    [Fact]
    public async Task UploadStream_TheDigestIsUnavailableUntilTheEnd()
    {
        await using var upload = new ContentUploadStream(new MemoryStream(File(ContentAssetKind.Pdf, 100)), ContentAssetKind.Pdf);
        Assert.True(await upload.ReadAsync(new byte[20]) > 0);
        Assert.Throws<InvalidOperationException>(() => upload.Sha256);
    }

    // ---------------------------------------------------------------- helpers

    private static byte[] Header(ContentAssetKind kind) => kind switch
    {
        ContentAssetKind.Pdf => PdfHeader,
        ContentAssetKind.Png => PngHeader,
        ContentAssetKind.Jpeg => JpegHeader,
        _ => WebpHeader,
    };

    private static byte[] File(ContentAssetKind kind, int size)
    {
        var bytes = new byte[size];
        Header(kind).AsSpan(0, Math.Min(size, Header(kind).Length)).CopyTo(bytes);
        for (var i = Header(kind).Length; i < size; i++)
        {
            bytes[i] = (byte)(i * 7);
        }

        return bytes;
    }

    private static async Task<byte[]> DrainAsync(Stream stream)
    {
        using var copy = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer)) > 0)
        {
            copy.Write(buffer, 0, read);
        }

        return copy.ToArray();
    }

    /// <summary>Returns at most <c>chunk</c> bytes per read, like a network stream.</summary>
    private sealed class TrickleStream(byte[] bytes, int chunk) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, chunk)], cancellationToken);
    }

    private sealed class CountingStream(byte[] bytes) : MemoryStream(bytes)
    {
        public long BytesRead { get; private set; }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await base.ReadAsync(buffer, cancellationToken);
            BytesRead += read;
            return read;
        }
    }
}

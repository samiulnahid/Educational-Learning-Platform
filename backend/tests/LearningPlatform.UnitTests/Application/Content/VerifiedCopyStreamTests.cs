using System.Security.Cryptography;
using LearningPlatform.Application.Content.Assets;

namespace LearningPlatform.UnitTests.Application.Content;

/// <summary>OB-61 part 2: a copied object must match its recorded size and SHA-256 exactly.</summary>
public sealed class VerifiedCopyStreamTests
{
    private static readonly byte[] Bytes = Enumerable.Range(0, 100_000).Select(i => (byte)(i * 13)).ToArray();

    [Fact]
    public async Task MatchingObject_IsPassedThrough()
    {
        await using var stream = new VerifiedCopyStream(new MemoryStream(Bytes), Bytes.Length, SHA256.HashData(Bytes));
        Assert.Equal(Bytes, await DrainAsync(stream));
    }

    [Fact]
    public async Task LargerObject_IsRefused_WithoutReadingFarPastTheRecordedSize()
    {
        var inner = new MemoryStream([.. Bytes, .. new byte[1_000_000]]);
        await using var stream = new VerifiedCopyStream(inner, Bytes.Length, SHA256.HashData(Bytes));
        await Assert.ThrowsAsync<ContentAssetIntegrityException>(() => DrainAsync(stream));
        Assert.Equal(Bytes.Length + 1, inner.Position);
    }

    [Fact]
    public async Task ShorterObject_IsRefused()
    {
        await using var stream = new VerifiedCopyStream(new MemoryStream(Bytes[..^1]), Bytes.Length, SHA256.HashData(Bytes));
        await Assert.ThrowsAsync<ContentAssetIntegrityException>(() => DrainAsync(stream));
    }

    [Fact]
    public async Task SameSizeDifferentContent_IsRefused()
    {
        var changed = Bytes.ToArray();
        changed[500] ^= 1;
        await using var stream = new VerifiedCopyStream(new MemoryStream(changed), Bytes.Length, SHA256.HashData(Bytes));
        await Assert.ThrowsAsync<ContentAssetIntegrityException>(() => DrainAsync(stream));
    }

    [Fact]
    public void SynchronousReads_AreNotSupported()
    {
        using var stream = new VerifiedCopyStream(new MemoryStream(Bytes), Bytes.Length, SHA256.HashData(Bytes));
        Assert.Throws<NotSupportedException>(() => stream.Read(new byte[10], 0, 10));
    }

    private static async Task<byte[]> DrainAsync(Stream stream)
    {
        using var copy = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(buffer)) > 0)
        {
            copy.Write(buffer, 0, read);
        }

        return copy.ToArray();
    }
}

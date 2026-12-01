using System.Buffers.Text;
using System.Security.Cryptography;
using LearningPlatform.Application.Identity.AccountTokens;

namespace LearningPlatform.IntegrationTests.Identity;

/// <summary>
/// <see cref="IAccountTokenFormat"/> (G1 Email Outbox, S1, review Option B): Identity's own account-token format check,
/// the one other modules use. No database: the implementation is a pure check, created here through its public interface
/// (it is internal to Infrastructure). Its DI registration is covered by the Notification integration tests.
/// </summary>
public sealed class AccountTokenFormatTests
{
    private const string KnownToken = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8"; // bytes 0..31, base64url

    private static readonly IAccountTokenFormat Format = (IAccountTokenFormat)Activator.CreateInstance(
        typeof(LearningPlatform.Infrastructure.DependencyInjection).Assembly.GetType(
            "LearningPlatform.Infrastructure.Identity.AccountTokens.AccountTokenFormat", throwOnError: true)!)!;

    [Fact]
    public void IsWellFormed_ForTokensInTheIssuedFormat_IsTrue()
    {
        Assert.True(Format.IsWellFormed(KnownToken));
        for (var i = 0; i < 20; i++)
        {
            Assert.True(Format.IsWellFormed(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32))));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh")] // 42 characters
    [InlineData("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8A")] // 44 characters
    [InlineData("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=")] // padded
    [InlineData("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh+")] // standard base64 '+'
    [InlineData("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh/")] // standard base64 '/'
    [InlineData("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh ")] // whitespace
    [InlineData("AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHhé")] // non-ASCII
    [InlineData(" AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8")] // surrounding whitespace
    public void IsWellFormed_ForNullOrMalformedValues_IsFalse(string? value)
    {
        Assert.False(Format.IsWellFormed(value));
    }

    /// <summary>
    /// The computed hash is cleared in a <c>finally</c> on every path and never leaves the method (only a bool is
    /// returned), so the clearing itself cannot be observed from outside; this pins that the result really is only that
    /// answer, the same for repeated calls (no state is kept between calls).
    /// </summary>
    [Fact]
    public void IsWellFormed_ReturnsOnlyTheAnswer_AndKeepsNoState()
    {
        Assert.Equal(typeof(bool), typeof(IAccountTokenFormat).GetMethod(nameof(IAccountTokenFormat.IsWellFormed))!.ReturnType);
        Assert.Empty(Format.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static |
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic));
        Assert.True(Format.IsWellFormed(KnownToken));
        Assert.False(Format.IsWellFormed(null));
        Assert.True(Format.IsWellFormed(KnownToken));
    }
}

using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using LearningPlatform.Application.Notification;
using LearningPlatform.Domain.Notification;

namespace LearningPlatform.UnitTests.Application.Notification;

/// <summary>
/// G1 finding L2: the types that carry a raw account token never let it take part in equality or hashing, and never
/// show it in <c>ToString()</c>. <see cref="AccountTokenEmail"/> is a class with reference equality;
/// <see cref="TokenPayloadResult.Valid"/> stays a record (its hierarchy must) with intentional reference equality.
/// Token checks use <see cref="Assert.False(bool)"/> so a failure never prints the token.
/// </summary>
public sealed class TokenBearingTypeTests
{
    // Synthetic, throwaway values (43 base64url characters each); never real tokens.
    private const string Token = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8";
    private const string OtherToken = "HxwdHBsaGRgXFhUUExIREA8ODQwLCgkIBwYFBAMCAQA";
    private static readonly Guid Recipient = Guid.Parse("0193a0b1-0000-7000-8000-000000000001");
    private static readonly DateTimeOffset ExpiresAt = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    // ------------------------------------------------------------ AccountTokenEmail

    [Fact]
    public void AccountTokenEmail_ToString_IsRedacted_InTheExactPreviousFormat()
    {
        var text = new AccountTokenEmail(OutboxMessageKind.Invitation, Recipient, Token, ExpiresAt).ToString();

        Assert.False(text.Contains(Token, StringComparison.Ordinal));
        Assert.Equal(
            "AccountTokenEmail { Kind = Invitation, RecipientUserId = 0193a0b1-0000-7000-8000-000000000001, "
            + "Token = [redacted], TokenExpiresAt = " + ExpiresAt.ToString("O", CultureInfo.InvariantCulture) + " }",
            text);
    }

    [Fact]
    public void AccountTokenEmail_Equality_IsByReference_NeverByValue()
    {
        var email = Email(Token);
        var sameValues = Email(Token);
        var otherToken = Email(OtherToken);
        var alias = email;

        Assert.True(email.Equals(alias));
        Assert.True(email == alias);
        Assert.False(email.Equals(sameValues));
        Assert.False(email.Equals((object)sameValues));
        Assert.False(email == sameValues);
        Assert.True(email != sameValues);
        Assert.False(email.Equals(otherToken));
        Assert.False(email.Equals(null));

        // Null with the operators (plain reference comparison: the class declares none), in both operand orders.
        Assert.False(email == null);
        Assert.True(email != null);
        Assert.False(null == email);
        Assert.True(null != email);

        Assert.Equal(3, new HashSet<AccountTokenEmail> { email, sameValues, otherToken }.Count); // never deduplicated by value
    }

    [Fact]
    public void AccountTokenEmail_HashCode_IsIdentityBased()
    {
        var email = Email(Token);

        Assert.Equal(RuntimeHelpers.GetHashCode(email), email.GetHashCode());
    }

    [Fact]
    public void AccountTokenEmail_KeepsItsFourReadOnlyProperties_AndIsNotARecord()
    {
        var type = typeof(AccountTokenEmail);
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        Assert.True(type.IsSealed);
        Assert.Null(type.GetMethod("<Clone>$", all));
        Assert.Null(type.GetProperty("EqualityContract", all));
        Assert.Null(type.GetMethod("Deconstruct", all));
        Assert.Null(type.GetMethod("op_Equality", all));
        Assert.Equal(typeof(object).GetMethod(nameof(Equals), [typeof(object)]), type.GetMethod(nameof(Equals), [typeof(object)])!.GetBaseDefinition());
        Assert.Single(type.GetMethods(BindingFlags.Public | BindingFlags.Instance), method => method.Name == nameof(Equals));

        Assert.Equal(
            [("Kind", typeof(OutboxMessageKind)), ("RecipientUserId", typeof(Guid)), ("Token", typeof(string)), ("TokenExpiresAt", typeof(DateTimeOffset))],
            type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(property => (property.Name, property.PropertyType)).Order());
        Assert.All(type.GetProperties(BindingFlags.Public | BindingFlags.Instance), property => Assert.Null(property.SetMethod));

        var constructor = Assert.Single(type.GetConstructors());
        Assert.Equal(
            [typeof(OutboxMessageKind), typeof(Guid), typeof(string), typeof(DateTimeOffset)],
            constructor.GetParameters().Select(parameter => parameter.ParameterType));

        var email = Email(Token);
        Assert.Equal((OutboxMessageKind.PasswordReset, Recipient, ExpiresAt), (email.Kind, email.RecipientUserId, email.TokenExpiresAt));
        Assert.True(email.Token == Token);
    }

    // ------------------------------------------------------------ TokenPayloadResult.Valid

    [Fact]
    public void Valid_ToString_IsRedacted()
    {
        var text = new TokenPayloadResult.Valid(Token).ToString();

        Assert.False(text.Contains(Token, StringComparison.Ordinal));
        Assert.Equal("Valid { Token = [redacted] }", text);
    }

    [Fact]
    public void Valid_Equality_IsByReference_OnEveryPath()
    {
        var valid = new TokenPayloadResult.Valid(Token);
        var sameToken = new TokenPayloadResult.Valid(Token);
        var otherToken = new TokenPayloadResult.Valid(OtherToken);
        var alias = valid;
        TokenPayloadResult asBase = valid;
        TokenPayloadResult sameTokenAsBase = sameToken;

        // The same instance, through every path.
        Assert.True(valid.Equals(alias));
        Assert.True(valid == alias);
        Assert.False(valid != alias);
        Assert.True(asBase.Equals(valid));
        Assert.True(object.Equals(valid, alias));

        // Another instance with the same token: typed, object, base-record and operator equality all agree.
        Assert.False(valid.Equals(sameToken));
        Assert.False(valid.Equals((object)sameToken));
        Assert.False(asBase.Equals(sameTokenAsBase));
        Assert.False(object.Equals(valid, sameToken));
        Assert.False(valid == sameToken);
        Assert.True(valid != sameToken);
        Assert.False(asBase == sameTokenAsBase);
        Assert.True(asBase != sameTokenAsBase);

        // Another token, null, a failure outcome, a copy.
        Assert.False(valid.Equals(otherToken));
        Assert.False(valid.Equals((TokenPayloadResult.Valid?)null));
        Assert.False(valid.Equals((object?)null));

        // Null with the record's operators, in both operand orders, typed and through the parent record.
        Assert.False(valid == null);
        Assert.True(valid != null);
        Assert.False(null == valid);
        Assert.True(null != valid);
        Assert.False(asBase == null);
        Assert.True(asBase != null);
        Assert.False(null == asBase);
        Assert.True(null != asBase);

        Assert.False(asBase.Equals(TokenPayloadResult.Invalid));
        Assert.False(valid.Equals(valid with { }));
        Assert.Equal(2, new HashSet<TokenPayloadResult> { valid, sameToken }.Count); // never deduplicated by value
    }

    [Fact]
    public void Valid_HashCode_IsIdentityBased()
    {
        var valid = new TokenPayloadResult.Valid(Token);
        TokenPayloadResult asBase = valid;

        Assert.Equal(RuntimeHelpers.GetHashCode(valid), valid.GetHashCode());
        Assert.Equal(RuntimeHelpers.GetHashCode(valid), asBase.GetHashCode());
    }

    [Fact]
    public void Valid_StillExposesItsTokenToCallers_AndMatchesPatterns()
    {
        TokenPayloadResult result = new TokenPayloadResult.Valid(Token);

        Assert.True(((TokenPayloadResult.Valid)result).Token == Token);
        Assert.True(result is TokenPayloadResult.Valid { Token: var property } && property == Token);
        Assert.True(result is TokenPayloadResult.Valid(var positional) && positional == Token);
        Assert.IsType<TokenPayloadResult.Valid>(result);
    }

    [Fact]
    public void FailureOutcomes_KeepRecordSingletonSemantics()
    {
        TokenPayloadResult[] failures =
        [
            TokenPayloadResult.Expired,
            TokenPayloadResult.Invalid,
            TokenPayloadResult.KeyRingUnavailable,
            TokenPayloadResult.KeyUnavailable,
        ];

        Assert.All(failures, failure => Assert.True(failure.Equals(failure)));
        Assert.Equal(failures.Length, failures.Distinct().Count());
        Assert.All(failures, failure => Assert.False(failure.Equals(new TokenPayloadResult.Valid(Token))));
    }

    private static AccountTokenEmail Email(string token) => new(OutboxMessageKind.PasswordReset, Recipient, token, ExpiresAt);
}

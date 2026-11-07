using System.Text.Json;
using LearningPlatform.Application.Common.Auditing;

namespace LearningPlatform.UnitTests.Application.Common;

public sealed class AuditRedactorTests
{
    [Theory]
    [InlineData("password")]
    [InlineData("Password")]
    [InlineData("PASSWORD")]
    [InlineData("newPassword")]
    [InlineData("password_hash")]
    [InlineData("passphrase")]
    [InlineData("pwd")]
    [InlineData("apiKey")]
    [InlineData("API_KEY")]
    [InlineData("APIKey")]
    [InlineData("signingKey")]
    [InlineData("key")]
    [InlineData("privateKeys")]
    [InlineData("refresh_token")]
    [InlineData("accessToken")]
    [InlineData("tokenHash")]
    [InlineData("token")]
    [InlineData("securityStamp")]
    [InlineData("security_stamp")]
    [InlineData("connectionString")]
    [InlineData("Cookie")]
    [InlineData("set-cookie")]
    [InlineData("Authorization")]
    [InlineData("authorizationHeader")]
    [InlineData("clientSecret")]
    [InlineData("certificatePassword")]
    [InlineData("certificateThumbprint")]
    [InlineData("pfx")]
    [InlineData("recoveryCodes")]
    [InlineData("otp")]
    [InlineData("totpSecret")]
    [InlineData("code")]
    [InlineData("verificationCode")]
    [InlineData("reset_code")]
    [InlineData("signature")]
    [InlineData("pinCode")]
    [InlineData("credentials")]
    public void IsSensitiveName_SecretFieldNames_ReturnsTrue(string name)
    {
        Assert.True(AuditRedactor.IsSensitiveName(name));
    }

    [Theory]
    [InlineData("email")]
    [InlineData("fullName")]
    [InlineData("role")]
    [InlineData("reason")]
    [InlineData("source")]
    [InlineData("entityId")]
    [InlineData("traceId")]
    [InlineData("correlationId")]
    [InlineData("keyId")]
    [InlineData("key_name")]
    [InlineData("keyboardLayout")]
    [InlineData("monkey")]
    [InlineData("turnkey")]
    [InlineData("tokenCount")]
    [InlineData("tokenType")]
    [InlineData("languageCode")]
    [InlineData("errorCode")]
    [InlineData("statusCode")]
    [InlineData("countryCode")]
    [InlineData("authorizationPolicy")]
    [InlineData("secretary")]
    [InlineData("passive")]
    [InlineData("emailConfirmed")]
    [InlineData("preferredLanguage")]
    public void IsSensitiveName_OrdinaryFieldNames_ReturnsFalse(string name)
    {
        Assert.False(AuditRedactor.IsSensitiveName(name));
    }

    [Theory]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.dozjgNryP4J3jVmNHl0w5N_XgL0n3I9PlFUP0THsR8U")]
    [InlineData("Bearer abc.def.ghi")]
    [InlineData("basic dXNlcjpwYXNz")]
    [InlineData("-----BEGIN PRIVATE KEY-----\nMIIEv...")]
    [InlineData("Host=localhost;Port=5433;Password=hunter2")]
    [InlineData("api_key=12345")]
    [InlineData("9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08")]
    [InlineData("Zm9vYmFyYmF6cXV4MTIzNDU2Nzg5MEFCQ0RFRkdISUpLTE1OT1A")]
    public void IsSensitiveValue_CredentialLikeValues_ReturnsTrue(string value)
    {
        Assert.True(AuditRedactor.IsSensitiveValue(value));
    }

    [Theory]
    [InlineData("00000000-0000-7000-8000-000000000001")]
    [InlineData("admin@example.com")]
    [InlineData("SuperAdmin")]
    [InlineData("identity.bootstrap.superadmin_exists")]
    [InlineData("2026-11-05T08:00:00+00:00")]
    [InlineData("https://www.example.com/bn/learn/class-10/mathematics/chapter-3")]
    [InlineData("this-is-a-long-lowercase-slug-for-class-10-chapter-3-and-more")]
    [InlineData("The password must be at least 10 characters long.")]
    [InlineData("বাংলা")]
    [InlineData("")]
    public void IsSensitiveValue_OrdinaryValues_ReturnsFalse(string value)
    {
        Assert.False(AuditRedactor.IsSensitiveValue(value));
    }

    [Fact]
    public void ToJson_NestedObjectsAndArrays_RedactsRecursivelyAndKeepsOrdinaryValues()
    {
        var json = AuditRedactor.ToJson(new Dictionary<string, object?>
        {
            ["email"] = "admin@example.com",
            ["Password"] = "correct horse battery staple",
            ["count"] = 3,
            ["confirmed"] = true,
            ["profile"] = new Dictionary<string, object?>
            {
                ["fullName"] = "Ada Lovelace",
                ["apiKey"] = "abc",
                ["nested"] = new Dictionary<string, object?> { ["refresh_token"] = "xyz", ["keyId"] = "k-1" },
            },
            ["sessions"] = new object[]
            {
                new Dictionary<string, object?> { ["id"] = "s1", ["token"] = "t1" },
                "Bearer leaked",
            },
        });

        using var document = JsonDocument.Parse(json!);
        var root = document.RootElement;
        Assert.Equal("admin@example.com", root.GetProperty("email").GetString());
        Assert.Equal(AuditRedactor.RedactedValue, root.GetProperty("Password").GetString());
        Assert.Equal(3, root.GetProperty("count").GetInt32());
        Assert.True(root.GetProperty("confirmed").GetBoolean());
        var profile = root.GetProperty("profile");
        Assert.Equal("Ada Lovelace", profile.GetProperty("fullName").GetString());
        Assert.Equal(AuditRedactor.RedactedValue, profile.GetProperty("apiKey").GetString());
        Assert.Equal(AuditRedactor.RedactedValue, profile.GetProperty("nested").GetProperty("refresh_token").GetString());
        Assert.Equal("k-1", profile.GetProperty("nested").GetProperty("keyId").GetString());
        var sessions = root.GetProperty("sessions");
        Assert.Equal("s1", sessions[0].GetProperty("id").GetString());
        Assert.Equal(AuditRedactor.RedactedValue, sessions[0].GetProperty("token").GetString());
        Assert.Equal(AuditRedactor.RedactedValue, sessions[1].GetString());
        Assert.DoesNotContain("correct horse", json, StringComparison.Ordinal);
        Assert.DoesNotContain("leaked", json, StringComparison.Ordinal);
    }

    [Fact]
    public void ToJson_SensitiveObjectValue_IsReplacedEntirely()
    {
        var json = AuditRedactor.ToJson(new Dictionary<string, object?>
        {
            ["credentials"] = new Dictionary<string, object?> { ["user"] = "u", ["value"] = "p" },
        });

        Assert.Equal("""{"credentials":"[redacted]"}""", json);
    }

    [Fact]
    public void ToJson_NoValues_ReturnsNull()
    {
        Assert.Null(AuditRedactor.ToJson(null));
        Assert.Null(AuditRedactor.ToJson(new Dictionary<string, object?>()));
    }

    [Fact]
    public void ToJson_DocumentTooLong_ReturnsTruncationMarker()
    {
        var json = AuditRedactor.ToJson(new Dictionary<string, object?> { ["note"] = string.Concat(Enumerable.Repeat("lorem ipsum ", AuditRedactor.MaxJsonLength / 12 + 1)) });

        Assert.Equal(AuditRedactor.TruncatedJson, json);
    }
}

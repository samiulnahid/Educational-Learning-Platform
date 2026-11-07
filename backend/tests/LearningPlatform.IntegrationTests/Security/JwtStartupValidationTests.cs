using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>
/// The API refuses to start with missing or weak JWT settings (decision S1-B, D15). The error names
/// the setting and never contains the configured value.
/// </summary>
public sealed class JwtStartupValidationTests
{
    private const string SecretMarker = "NOT-BASE64-SECRET-MARKER-7f3a";

    [Theory]
    [InlineData("Jwt:SigningKey", "", "Jwt:SigningKey is required")]
    [InlineData("Jwt:SigningKey", SecretMarker, "Jwt:SigningKey must be base64")]
    [InlineData("Jwt:SigningKey", "c2hvcnQta2V5LTE2Ynl0ZXM=", "at least 256 bits")] // 16 bytes
    [InlineData("Jwt:PreviousSigningKeys:0", SecretMarker, "Jwt:PreviousSigningKeys:0 must be base64")]
    [InlineData("Jwt:Issuer", "", "Jwt:Issuer is required")]
    [InlineData("Jwt:Audience", "", "Jwt:Audience is required")]
    [InlineData("Jwt:AccessTokenMinutes", "0", "Jwt:AccessTokenMinutes must be between 1 and 60")]
    public void Start_InvalidJwtSettings_FailsWithoutRevealingTheValue(string key, string value, string expectedMessage)
    {
        using var factory = new ApiFactory().WithWebHostBuilder(builder => builder.UseSetting(key, value));

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        var messages = string.Join(" | ", Flatten(exception).Select(e => e.Message));
        Assert.Contains(expectedMessage, messages, StringComparison.Ordinal);
        Assert.DoesNotContain(SecretMarker, messages, StringComparison.Ordinal);
        Assert.DoesNotContain(TestJwt.SigningKey, messages, StringComparison.Ordinal);
    }

    private static IEnumerable<Exception> Flatten(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            yield return current;
            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions.SelectMany(Flatten))
                {
                    yield return inner;
                }
            }
        }
    }
}

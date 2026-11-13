using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.TwoFactor;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.IntegrationTests.Security;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// Two-factor helpers for the S2.5 tests: an independent RFC 6238 code generator (the oracle the production
/// implementation is checked against), enrollment through the production services, and a complete SuperAdmin sign-in
/// over HTTP (password, then code). Test-only secrets; never real credentials.
/// </summary>
public static class TestTwoFactor
{
    public const string VerifyPath = "/api/v1/auth/2fa/verify";
    public const string SetupPath = "/api/v1/me/2fa/setup";
    public const string EnablePath = "/api/v1/me/2fa/enable";
    public const string RecoveryCodesPath = "/api/v1/me/2fa/recovery-codes";

    public sealed record Enrolled(string Secret, IReadOnlyList<string> RecoveryCodes);

    public static long StepOf(DateTimeOffset at) => at.ToUnixTimeSeconds() / 30;

    /// <summary>RFC 6238 / RFC 4226: HMAC-SHA-1 of the big-endian step, dynamic truncation, 6 digits.</summary>
    public static string Code(string base32Secret, long step)
    {
        var key = DecodeBase32(base32Secret);
        var counter = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        var hash = HMACSHA1.HashData(key, counter);
        var offset = hash[^1] & 0x0F;
        var value = ((hash[offset] & 0x7F) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        return (value % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    public static string CodeAt(string base32Secret, DateTimeOffset at) => Code(base32Secret, StepOf(at));

    public static byte[] DecodeBase32(string text)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in text)
        {
            buffer = (buffer << 5) | alphabet.IndexOf(c, StringComparison.Ordinal);
            bits += 5;
            if (bits >= 8)
            {
                bytes.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }

        return bytes.ToArray();
    }

    /// <summary>
    /// Enrolls the user as the enable step would (production services, one transaction): a new secret, 2FA enabled with
    /// an accepted step two periods in the past (so the current code is usable), and 10 recovery codes.
    /// </summary>
    public static async Task<Enrolled> EnrollAsync(AuthApiFactory factory, Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<ITwoFactorAccountService>();
        return await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async token =>
        {
            var account = await accounts.LockAsync(userId, token) ?? throw new InvalidOperationException("Unknown test user.");
            var pending = accounts.CreatePendingSecret(account.Email);
            await accounts.EnableAsync(userId, pending.ProtectedSecret, StepOf(factory.Clock.GetUtcNow()) - 2, token);
            var codes = await accounts.ReplaceRecoveryCodesAsync(userId, token);
            return new Enrolled(pending.Secret, codes.Codes);
        });
    }

    /// <summary>POSTs JSON (or nothing) with the given cookies through the browser-like client (Origin and CSRF added).</summary>
    public static async Task<HttpResponseMessage> PostAsync(HttpClient browserClient, string path, object? body, string? cookies)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (!string.IsNullOrEmpty(cookies))
        {
            request.Headers.Add("Cookie", cookies);
        }

        return await browserClient.SendAsync(request);
    }

    /// <summary>The <c>lp_2fa=value</c> pair a response set, or <c>null</c>.</summary>
    public static string? Challenge(HttpResponseMessage response) => TestAccounts.CookiePair(response, AuthCookieNames.TwoFactorChallenge);

    /// <summary>
    /// Password, then the current code (after advancing the clock one period, so the code is never a replay of an
    /// earlier one in the same test). Returns the verify response (200 with the session cookies on success).
    /// </summary>
    public static async Task<HttpResponseMessage> SignInAsync(HttpClient browserClient, AuthApiFactory factory, string email, string secret)
    {
        var login = await TestAccounts.LoginAsync(browserClient, email, TestAccounts.Password);
        if (login.StatusCode != HttpStatusCode.Accepted)
        {
            throw new InvalidOperationException($"Expected the 202 challenge, got {(int)login.StatusCode}.");
        }

        factory.Clock.Advance(TimeSpan.FromSeconds(30));
        return await PostAsync(browserClient, VerifyPath, new TwoFactorVerifyRequest(CodeAt(secret, factory.Clock.GetUtcNow()), null), Challenge(login));
    }
}

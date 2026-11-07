using System.Net.Http.Json;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>Accounts with passwords, created through Identity, and a sign-in helper for tests.</summary>
public static class TestAccounts
{
    /// <summary>A valid password (10+ characters, D15). Test-only; never a real credential.</summary>
    public const string Password = "correct-horse-battery";

    public sealed record Account(Guid Id, string Email);

    public static async Task<Account> CreateAsync(
        WebApplicationFactory<Program> factory,
        string role = SystemRoles.AcademicAdmin,
        string? password = Password,
        bool emailConfirmed = true,
        string? preferredLanguage = null)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var email = $"login-{Guid.NewGuid():N}@example.com";
        var user = new ApplicationUser(email, "Login Test", SystemRoles.All.Single(r => r.Name == role).Id, preferredLanguage)
        {
            EmailConfirmed = emailConfirmed,
        };

        await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async _ =>
        {
            var result = password is null ? await userManager.CreateAsync(user) : await userManager.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException("Test account could not be created: " + string.Join(", ", result.Errors.Select(e => e.Code)));
            }
        });

        return new Account(user.Id, email);
    }

    /// <summary>POSTs a sign-in through the browser-like client (Origin and CSRF token added).</summary>
    public static async Task<HttpResponseMessage> LoginAsync(HttpClient browserClient, string email, string password, string? cookies = null, string? language = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new LoginRequest(email, password)),
        };
        if (cookies is not null)
        {
            request.Headers.Add("Cookie", cookies);
        }

        if (language is not null)
        {
            request.Headers.Add("Accept-Language", language);
        }

        return await browserClient.SendAsync(request);
    }

    /// <summary>The <c>name=value</c> pair of a cookie set by a response.</summary>
    public static string? CookiePair(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues("Set-Cookie", out var values)
            ? values.FirstOrDefault(v => v.StartsWith(name + "=", StringComparison.Ordinal))?.Split(';')[0]
            : null;

    /// <summary>The attributes of a cookie set by a response, lower-cased.</summary>
    public static IReadOnlyList<string> CookieAttributes(HttpResponseMessage response, string name) =>
        response.Headers.GetValues("Set-Cookie")
            .Single(v => v.StartsWith(name + "=", StringComparison.Ordinal))
            .Split(';').Skip(1).Select(part => part.Trim().ToLowerInvariant()).ToList();
}

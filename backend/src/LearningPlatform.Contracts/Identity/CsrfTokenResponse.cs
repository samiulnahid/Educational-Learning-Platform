namespace LearningPlatform.Contracts.Identity;

/// <summary>
/// Anti-forgery request token for the <c>X-CSRF-TOKEN</c> header. It is bound to the antiforgery
/// cookie and to the caller (anonymous or signed in), so fetch a new one after signing in or out, and
/// once more when a request fails with <c>auth.csrf_invalid</c>.
/// </summary>
public sealed record CsrfTokenResponse(string Token);

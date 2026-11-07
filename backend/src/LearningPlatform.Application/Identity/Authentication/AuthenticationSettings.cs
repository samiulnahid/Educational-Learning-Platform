namespace LearningPlatform.Application.Identity.Authentication;

/// <summary>
/// Session settings (D15, section <c>Auth</c>). The access-token lifetime is part of the JWT settings.
/// </summary>
/// <param name="RefreshTokenLifetime">Sliding session lifetime: 14 days from sign-in or the latest refresh.</param>
/// <param name="RefreshReuseGrace">
/// How long a just-consumed refresh token is answered with <c>409 auth.refresh_in_progress</c> instead of
/// being treated as stolen, when it is the immediate predecessor of the current token (default 10 s).
/// </param>
public sealed record AuthenticationSettings(TimeSpan RefreshTokenLifetime, TimeSpan RefreshReuseGrace);

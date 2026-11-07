namespace LearningPlatform.Application.Identity.Authentication;

/// <summary>
/// The signed-in user's safe profile for the current request, captured by the session check (one
/// PostgreSQL query per request, S1.3c), so <c>GET /me</c> needs no second query. <c>null</c> when the
/// request is not authenticated.
/// </summary>
public interface ICurrentUserProfile
{
    CurrentUserProfile? Profile { get; }
}

/// <summary>Only safe values: never hashes, stamps, tokens or lockout data.</summary>
public sealed record CurrentUserProfile(
    Guid UserId,
    Guid SessionId,
    string Role,
    string Email,
    string FullName,
    string? PreferredLanguageCode);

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

/// <summary>
/// Only safe values: never hashes, stamps, tokens or lockout data. <paramref name="Permissions"/> are the
/// permissions resolved by the same query (S2.1b: SuperAdmin all, AcademicAdmin and Marketing their stored mappings,
/// everyone else none); they are never taken from the access token or the client.
/// </summary>
public sealed record CurrentUserProfile(
    Guid UserId,
    Guid SessionId,
    string Role,
    string Email,
    string FullName,
    string? PreferredLanguageCode,
    IReadOnlyList<string> Permissions);

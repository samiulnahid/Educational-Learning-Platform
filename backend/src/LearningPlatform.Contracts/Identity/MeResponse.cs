namespace LearningPlatform.Contracts.Identity;

/// <summary>
/// The signed-in user, as returned by sign-in (and <c>GET /api/v1/me</c> from S1.3f). Only safe values:
/// never tokens, password hashes, security stamps, lockout data or status internals.
/// </summary>
/// <param name="Id">The user id.</param>
/// <param name="Email">The user's own email address.</param>
/// <param name="FullName">Display name.</param>
/// <param name="Role">One of the four system roles.</param>
/// <param name="Permissions">Permission codes the user holds (SuperAdmin: all). Resolved on the server.</param>
/// <param name="PreferredLanguage"><c>bn</c>, <c>en</c>, or <c>null</c> to follow the platform default.</param>
/// <param name="EffectiveLanguage">The language the interface uses for this user.</param>
/// <param name="Session">The current session.</param>
/// <param name="StudentClassAccess">A Student's declared, approved and primary class (S4.3); <c>null</c> for every other role.</param>
public sealed record MeResponse(
    Guid Id,
    string Email,
    string FullName,
    string Role,
    IReadOnlyList<string> Permissions,
    string? PreferredLanguage,
    string EffectiveLanguage,
    MeSessionResponse Session,
    MeStudentClassAccessResponse? StudentClassAccess);

/// <param name="Id">The session id (the token's <c>sid</c>).</param>
/// <param name="AccessTokenExpiresAt">When the current access token expires (UTC); refresh before then.</param>
public sealed record MeSessionResponse(Guid Id, DateTimeOffset AccessTokenExpiresAt);

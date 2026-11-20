using LearningPlatform.Contracts.Identity;

namespace LearningPlatform.API.Controllers.V1.Identity;

/// <summary>
/// Builds <see cref="MeResponse"/> the same way for sign-in and <c>GET /me</c>. The permissions are the ones resolved
/// from PostgreSQL for the user's role (S2.1b), never derived here.
/// </summary>
internal static class MeResponses
{
    public static MeResponse Create(
        Guid userId,
        string email,
        string fullName,
        string role,
        IReadOnlyList<string> permissions,
        string? preferredLanguage,
        string defaultLanguage,
        Guid sessionId,
        DateTimeOffset accessTokenExpiresAt,
        MeStudentClassAccessResponse? studentClassAccess) =>
        new(
            userId,
            email,
            fullName,
            role,
            permissions,
            preferredLanguage,
            preferredLanguage ?? defaultLanguage,
            new MeSessionResponse(sessionId, accessTokenExpiresAt),
            studentClassAccess);
}

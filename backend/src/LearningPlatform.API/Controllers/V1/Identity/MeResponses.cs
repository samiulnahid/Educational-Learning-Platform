using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Identity;

namespace LearningPlatform.API.Controllers.V1.Identity;

/// <summary>Builds <see cref="MeResponse"/> the same way for sign-in and <c>GET /me</c>.</summary>
internal static class MeResponses
{
    public static MeResponse Create(
        Guid userId,
        string email,
        string fullName,
        string role,
        string? preferredLanguage,
        string defaultLanguage,
        Guid sessionId,
        DateTimeOffset accessTokenExpiresAt) =>
        new(
            userId,
            email,
            fullName,
            role,
            RolePermissions.For(role),
            preferredLanguage,
            preferredLanguage ?? defaultLanguage,
            new MeSessionResponse(sessionId, accessTokenExpiresAt));
}

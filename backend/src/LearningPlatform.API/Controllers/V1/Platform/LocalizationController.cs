using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.Application.Platform.Localization.GetLocalizationSettings;
using LearningPlatform.Contracts.Platform;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Platform;

/// <summary>
/// Platform localization settings.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/localization")]
[AllowAnonymous]
public sealed class LocalizationController(GetLocalizationSettingsHandler handler) : ApiControllerBase
{
    /// <summary>
    /// Returns the platform default language and the enabled languages. Public: the frontend uses it to
    /// choose a language when the visitor has no preference. Contains no user or sensitive data.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<LocalizationSettingsResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<LocalizationSettingsResponse>> Get(CancellationToken cancellationToken) =>
        Ok(await handler.HandleAsync(cancellationToken));
}

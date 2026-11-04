using LearningPlatform.Application.Platform.Localization;
using Microsoft.AspNetCore.Localization;

namespace LearningPlatform.API.Common.Localization;

/// <summary>
/// Last request-culture provider: the platform default language (a platform setting, read from the
/// in-memory localization settings, never from the database on the request path). Used when
/// <c>Accept-Language</c> is missing or names no supported language.
/// </summary>
public sealed class PlatformDefaultRequestCultureProvider : RequestCultureProvider
{
    public override async Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
    {
        var reader = httpContext.RequestServices.GetRequiredService<ILocalizationSettingsReader>();
        var settings = await reader.GetAsync(httpContext.RequestAborted);
        return new ProviderCultureResult(settings.DefaultLanguage);
    }
}

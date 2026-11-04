using System.Globalization;
using LearningPlatform.Application.Common.Localization;
using Microsoft.AspNetCore.Localization;

namespace LearningPlatform.API.Common.Localization;

public static class LocalizationExtensions
{
    /// <summary>
    /// Request localization for the supported languages (<c>bn</c>, <c>en</c>):
    /// <c>Accept-Language</c> → platform default. Query-string and cookie providers are not used.
    /// The chosen language is echoed in <c>Content-Language</c>. It never affects authorization.
    /// </summary>
    public static IServiceCollection AddApiLocalization(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddLocalization();

        services.Configure<RequestLocalizationOptions>(options =>
        {
            var cultures = SupportedLanguages.All.Select(language => new CultureInfo(language.Code)).ToList();
            options.SupportedCultures = cultures;
            options.SupportedUICultures = cultures;
            // Only reached if every provider fails; normally the platform-default provider answers.
            options.DefaultRequestCulture = new RequestCulture(
                configuration["Localization:DefaultLanguage"] ?? SupportedLanguages.All[0].Code);
            options.RequestCultureProviders =
            [
                new AcceptLanguageHeaderRequestCultureProvider(),
                new PlatformDefaultRequestCultureProvider(),
            ];
            options.ApplyCurrentCultureToResponseHeaders = true;
        });

        return services;
    }
}

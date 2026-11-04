using FluentValidation;
using LearningPlatform.Application.Platform.Localization.GetLocalizationSettings;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registers Application-layer services: validators and use-case handlers.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);

        // Module use-case handlers are registered here as modules are added.
        services.AddScoped<GetLocalizationSettingsHandler>();

        return services;
    }
}

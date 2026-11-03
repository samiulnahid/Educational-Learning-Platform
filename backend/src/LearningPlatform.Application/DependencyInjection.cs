using FluentValidation;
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

        // Module use-case handlers are registered here as modules are added,
        // e.g. services.AddAcademicModule();

        return services;
    }
}

using Asp.Versioning.ApiExplorer;
using LearningPlatform.API.Common.Cors;
using LearningPlatform.API.Common.Health;
using LearningPlatform.API.Common.Middleware;
using Microsoft.AspNetCore.HttpOverrides;
using Serilog;

namespace LearningPlatform.API.Common.Extensions;

public static class WebApplicationExtensions
{
    /// <summary>
    /// Configures the HTTP request pipeline. Order matters.
    /// </summary>
    public static WebApplication UseApiPipeline(this WebApplication app)
    {
        // TLS terminates at Cloudflare / the reverse proxy; trusted proxies are configured per deployment.
        app.UseForwardedHeaders(new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
        });

        app.UseMiddleware<CorrelationIdMiddleware>();

        // Before the exception handler, so error responses use the request's language.
        app.UseRequestLocalization();

        app.UseSerilogRequestLogging();

        app.UseExceptionHandler();
        app.UseStatusCodePages();

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        if (app.Configuration.GetValue<bool>("Swagger:Enabled"))
        {
            app.UseSwagger();
            app.UseSwaggerUI(options =>
            {
                foreach (var description in app.DescribeApiVersions())
                {
                    options.SwaggerEndpoint(
                        $"/swagger/{description.GroupName}/swagger.json",
                        $"LearningPlatform API {description.GroupName.ToUpperInvariant()}");
                }
            });
        }

        app.UseCors(CorsExtensions.FrontendPolicy);

        app.UseAuthentication();
        app.UseAuthorization();

        app.MapHealthEndpoints();
        app.MapControllers();

        return app;
    }
}

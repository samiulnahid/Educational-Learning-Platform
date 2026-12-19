using Asp.Versioning.ApiExplorer;
using LearningPlatform.API.Common.Cors;
using LearningPlatform.API.Common.Health;
using LearningPlatform.API.Common.Middleware;
using LearningPlatform.API.Common.Security;
using LearningPlatform.API.Common.Security.Csrf;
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
        // Before anything that logs or returns the request path: secrets in an address (route values marked
        // [SensitiveRouteValue], such as the fake video provider's one-time upload token) become placeholders. Routing has
        // already run (WebApplication adds UseRouting at the start), so the endpoint still receives the real value.
        app.UseMiddleware<SensitiveRouteValueMiddleware>();

        // First, so every response carries the security headers (S1.8, S2.7), errors and redirects included.
        // Swagger UI gets its own CSP only in Development with Swagger enabled (D6); elsewhere the strict API policy.
        app.UseMiddleware<SecurityHeadersMiddleware>(new SecurityHeadersOptions(
            SwaggerUiException: app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Swagger:Enabled")));

        // TLS terminates at Cloudflare / the reverse proxy. Forwarded headers are honored only from trusted
        // proxies (loopback, plus ForwardedHeaders:KnownProxies / KnownNetworks; ForwardedHeadersSetup).
        app.UseForwardedHeaders();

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

        // Endpoint request-body limits ([RequestSizeLimit]) on every server, before anything reads a body (L6.3).
        app.UseMiddleware<RequestBodyLimitMiddleware>();

        app.UseCors(CorsExtensions.FrontendPolicy);

        // CSRF defence for state-changing requests (security-zone §5.2): the origin check runs before
        // authentication; the anti-forgery token check after authorization, because the token is bound
        // to the authenticated caller.
        app.UseMiddleware<OriginValidationMiddleware>();
        app.UseRateLimiter(); // per-endpoint policies (sign-in, CSRF), before any authentication work
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseMiddleware<CsrfValidationMiddleware>();

        app.MapHealthEndpoints();
        app.MapControllers();

        return app;
    }
}

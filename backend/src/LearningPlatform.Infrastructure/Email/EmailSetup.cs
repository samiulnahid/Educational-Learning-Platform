using LearningPlatform.Application.Common.Email;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LearningPlatform.Infrastructure.Email;

/// <summary>
/// Section <c>Email</c> (decision D6, S1.4c). <see cref="Delivery"/>: <c>Disabled</c> (default; no provider is
/// configured, so nothing can be sent and email-dependent use cases answer "unavailable") or
/// <c>Development</c> (Development environment only: the message, including its one-time link, is written to
/// the server log and not sent). A production provider is deferred.
/// </summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";
    public const string Disabled = "Disabled";
    public const string Development = "Development";

    public string Delivery { get; set; } = Disabled;
}

/// <summary>Section <c>Frontend</c>: the public frontend URL that account-email links point to.</summary>
public sealed class FrontendOptions
{
    public const string SectionName = "Frontend";

    /// <summary>
    /// Absolute <c>http(s)</c> URL without query, fragment or user info, e.g. <c>https://www.example.com</c>;
    /// Development: <c>http://localhost:15300</c> (appsettings.Development.json). HTTPS outside Development.
    /// </summary>
    public string? BaseUrl { get; set; }
}

internal sealed class EmailOptionsValidator(IHostEnvironment environment) : IValidateOptions<EmailOptions>
{
    public ValidateOptionsResult Validate(string? name, EmailOptions options) => options.Delivery switch
    {
        EmailOptions.Disabled => ValidateOptionsResult.Success,
        EmailOptions.Development when environment.IsDevelopment() => ValidateOptionsResult.Success,
        EmailOptions.Development => ValidateOptionsResult.Fail(
            "Email:Delivery = Development is allowed only in the Development environment (it writes one-time links to the log)."),
        _ => ValidateOptionsResult.Fail("Email:Delivery must be 'Disabled' or 'Development'. No email provider is configured yet."),
    };
}

internal sealed class FrontendOptionsValidator(IHostEnvironment environment) : IValidateOptions<FrontendOptions>
{
    public ValidateOptionsResult Validate(string? name, FrontendOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.BaseUrl))
        {
            return ValidateOptionsResult.Fail("Frontend:BaseUrl is required: the public URL of the frontend, e.g. https://www.example.com.");
        }

        if (!Uri.TryCreate(options.BaseUrl.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || !string.IsNullOrEmpty(uri.UserInfo))
        {
            return ValidateOptionsResult.Fail("Frontend:BaseUrl must be an absolute http(s) URL without query, fragment or user info.");
        }

        if (uri.Scheme != Uri.UriSchemeHttps && !environment.IsDevelopment())
        {
            return ValidateOptionsResult.Fail("Frontend:BaseUrl must use https outside Development.");
        }

        return ValidateOptionsResult.Success;
    }
}

/// <summary>Registers email delivery, the account emails and the frontend links.</summary>
internal static class EmailSetup
{
    public static void AddEmail(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<EmailOptions>().Bind(configuration.GetSection(EmailOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<EmailOptions>, EmailOptionsValidator>();
        services.AddOptions<FrontendOptions>().Bind(configuration.GetSection(FrontendOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<FrontendOptions>, FrontendOptionsValidator>();

        services.AddSingleton<IEmailSender>(sp =>
            sp.GetRequiredService<IOptions<EmailOptions>>().Value.Delivery == EmailOptions.Development
                ? new DevelopmentEmailSender(sp.GetRequiredService<ILogger<DevelopmentEmailSender>>())
                : new DisabledEmailSender());
        services.AddSingleton<IFrontendLinks, FrontendLinks>();
        services.AddScoped<IAccountEmails, AccountEmails>();
    }
}

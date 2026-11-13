using System.Diagnostics;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Privacy;
using LearningPlatform.Application.Identity;
using LearningPlatform.Application.Identity.Bootstrap.BootstrapSuperAdmin;

namespace LearningPlatform.API.Common.Commands;

/// <summary>
/// The one-shot command mode of the API that creates the first SuperAdmin (decision D9, S1-D):
/// <c>dotnet run --project src/LearningPlatform.API -- bootstrap-superadmin</c>.
/// <list type="bullet">
/// <item>Entered only when the first argument is exactly <see cref="CommandName"/>; the web server
/// and the hosted services are never started.</item>
/// <item>Reads <c>Bootstrap:SuperAdmin:Email</c>, <c>FullName</c>, <c>Password</c> and the optional
/// <c>PreferredLanguage</c> from configuration: user secrets (Development) or environment variables
/// <c>Bootstrap__SuperAdmin__*</c>.</item>
/// <item>Never prints or logs the password or the configuration; the email appears masked.</item>
/// </list>
/// </summary>
public static partial class BootstrapSuperAdminCli
{
    public const string CommandName = "bootstrap-superadmin";
    public const string ConfigurationSection = "Bootstrap:SuperAdmin";

    /// <summary>Process exit codes (approved S1.2 decision E).</summary>
    public static class ExitCodes
    {
        public const int Success = 0;
        public const int UnexpectedError = 1;
        public const int InvalidInput = 2;
        public const int SuperAdminExists = 3;
    }

    public static bool IsRequested(IReadOnlyList<string> args) =>
        args.Count > 0 && string.Equals(args[0], CommandName, StringComparison.Ordinal);

    /// <summary>The request context of one command run: no IP, a fixed user agent, a new correlation id.</summary>
    public static IRequestContext CreateRequestContext(string commandName = CommandName) =>
        new CommandRequestContext(Guid.NewGuid().ToString("N"), commandName);

    public static async Task<int> RunAsync(
        IServiceProvider services,
        IConfiguration configuration,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var section = configuration.GetSection(ConfigurationSection);
        var command = new BootstrapSuperAdminCommand(
            section["Email"] ?? string.Empty,
            section["FullName"] ?? string.Empty,
            section["Password"] ?? string.Empty,
            section["PreferredLanguage"]);

        try
        {
            await using var scope = services.CreateAsyncScope();
            LogStarting(logger, scope.ServiceProvider.GetRequiredService<IRequestContext>().CorrelationId);

            var result = await scope.ServiceProvider.GetRequiredService<BootstrapSuperAdminHandler>()
                .HandleAsync(command, cancellationToken);

            if (result.IsSuccess)
            {
                LogCreated(logger, result.Value, EmailMask.Mask(command.Email));
                LogRemovePasswordSecret(logger);
                return ExitCodes.Success;
            }

            var error = result.Error!;
            if (error.Code == IdentityErrorCodes.SuperAdminExists)
            {
                LogRefused(logger, error.Code, error.Message);
                return ExitCodes.SuperAdminExists;
            }

            LogInvalid(logger, error.Code, error.Message);
            return ExitCodes.InvalidInput;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The command (and so the password) is never part of the message or the exception.
            LogFailed(logger, ex);
            return ExitCodes.UnexpectedError;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "SuperAdmin bootstrap started (correlation id {CorrelationId})")]
    private static partial void LogStarting(ILogger logger, string? correlationId);

    [LoggerMessage(Level = LogLevel.Information, Message = "SuperAdmin {UserId} created for {MaskedEmail}")]
    private static partial void LogCreated(ILogger logger, Guid userId, string maskedEmail);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Remove Bootstrap:SuperAdmin:Password from user secrets or the environment now; it is no longer needed")]
    private static partial void LogRemovePasswordSecret(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "SuperAdmin bootstrap refused ({ErrorCode}): {Reason}")]
    private static partial void LogRefused(ILogger logger, string errorCode, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "SuperAdmin bootstrap rejected the configuration ({ErrorCode}): {Reason}")]
    private static partial void LogInvalid(ILogger logger, string errorCode, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "SuperAdmin bootstrap failed unexpectedly; nothing was committed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    private sealed class CommandRequestContext(string correlationId, string commandName) : IRequestContext
    {
        public string? IpAddress => null;

        public string? UserAgent => "LearningPlatform.API " + commandName;

        public string? CorrelationId => correlationId;

        public string? TraceId => Activity.Current?.TraceId.ToString();
    }
}

using LearningPlatform.Application.Common.Privacy;
using LearningPlatform.Application.Identity;
using LearningPlatform.Application.Identity.TwoFactor.RecoveryCodes;

namespace LearningPlatform.API.Common.Commands;

/// <summary>
/// The local break-glass command of S2.5-11 (security-zone §2d), for a SuperAdmin who lost the authenticator and every
/// recovery code: <c>dotnet run --project src/LearningPlatform.API -- reset-superadmin-2fa --email &lt;address&gt;
/// --confirm &lt;address&gt;</c>.
/// <list type="bullet">
/// <item>A one-shot command mode like the bootstrap (S1-D): entered only when the first argument is exactly
/// <see cref="CommandName"/>; the web server and the hosted services never start, so there is no HTTP way to it.</item>
/// <item>Explicit operator confirmation: <c>--confirm</c> must repeat <c>--email</c> exactly. Both are read only from the
/// command line (never from configuration or the environment).</item>
/// <item>Effect (one transaction): 2FA disabled, secret, recovery codes and replay marker removed, security stamp renewed,
/// challenges superseded, every session revoked, and <c>identity.superadmin_two_factor_reset</c> audited. The next sign-in
/// must enroll again.</item>
/// <item>The email appears masked in the output; no secret is ever printed.</item>
/// </list>
/// </summary>
public static partial class ResetSuperAdminTwoFactorCli
{
    public const string CommandName = "reset-superadmin-2fa";

    /// <summary>Process exit codes.</summary>
    public static class ExitCodes
    {
        public const int Success = 0;
        public const int UnexpectedError = 1;
        public const int InvalidInput = 2;
        public const int AccountNotFound = 3;
        public const int NotEnrolled = 4;
    }

    public static bool IsRequested(IReadOnlyList<string> args) =>
        args.Count > 0 && string.Equals(args[0], CommandName, StringComparison.Ordinal);

    /// <summary>The value after <c>--name</c> (or of <c>--name=value</c>) in the command's own arguments, or <c>null</c>.</summary>
    internal static string? Argument(IReadOnlyList<string> args, string name)
    {
        var flag = "--" + name;
        for (var i = 1; i < args.Count; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.Ordinal))
            {
                return i + 1 < args.Count ? args[i + 1] : null;
            }

            if (args[i].StartsWith(flag + "=", StringComparison.Ordinal))
            {
                return args[i][(flag.Length + 1)..];
            }
        }

        return null;
    }

    /// <summary>Runs the reset. <paramref name="args"/> is the full command line, starting with <see cref="CommandName"/>.</summary>
    public static async Task<int> RunAsync(IServiceProvider services, IReadOnlyList<string> args, ILogger logger, CancellationToken cancellationToken = default)
    {
        var email = Argument(args, "email") ?? string.Empty;
        var confirmation = Argument(args, "confirm") ?? string.Empty;

        try
        {
            await using var scope = services.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<ResetSuperAdminTwoFactorHandler>()
                .HandleAsync(new ResetSuperAdminTwoFactorCommand(email, confirmation), cancellationToken);
            if (result.IsSuccess)
            {
                LogReset(logger, result.Value, EmailMask.Mask(email));
                return ExitCodes.Success;
            }

            var error = result.Error!;
            LogRefused(logger, error.Code, error.Message);
            return error.Code switch
            {
                IdentityErrorCodes.TwoFactorResetAccountNotFound => ExitCodes.AccountNotFound,
                IdentityErrorCodes.TwoFactorResetNotEnrolled => ExitCodes.NotEnrolled,
                _ => ExitCodes.InvalidInput,
            };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailed(logger, ex);
            return ExitCodes.UnexpectedError;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Two-factor authentication of SuperAdmin {UserId} ({MaskedEmail}) was reset; every session ended. The next sign-in must enroll again")]
    private static partial void LogReset(ILogger logger, Guid userId, string maskedEmail);

    [LoggerMessage(Level = LogLevel.Error, Message = "Two-factor reset refused ({ErrorCode}): {Reason}")]
    private static partial void LogRefused(ILogger logger, string errorCode, string reason);

    [LoggerMessage(Level = LogLevel.Error, Message = "Two-factor reset failed unexpectedly; nothing was committed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}

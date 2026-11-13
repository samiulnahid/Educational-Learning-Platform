using FluentValidation;
using LearningPlatform.Application.Identity.Authentication.Login;
using LearningPlatform.Contracts.Identity;

namespace LearningPlatform.Application.Identity.TwoFactor;

/// <summary>
/// Shapes of the two-factor requests only (S2.5). Whether a code is right is decided by the handlers, which count
/// every wrong code toward lockout; these bounds only cap the work per request. Messages never echo values.
/// </summary>
internal static class TwoFactorRequestLimits
{
    /// <summary>A TOTP code: 6 digits, spaces allowed (<c>123 456</c>).</summary>
    public const int CodeMaxLength = 16;

    /// <summary>A recovery code: 16 characters in groups (<c>ABCD-EFGH-…</c>), spaces and hyphens allowed.</summary>
    public const int RecoveryCodeMaxLength = 40;
}

internal sealed class TwoFactorVerifyRequestValidator : AbstractValidator<TwoFactorVerifyRequest>
{
    public TwoFactorVerifyRequestValidator()
    {
        // Exactly one of the two (FluentValidation's built-in, localized messages).
        RuleFor(request => request.Code).NotEmpty().When(request => string.IsNullOrWhiteSpace(request.RecoveryCode));
        RuleFor(request => request.RecoveryCode).Empty().When(request => !string.IsNullOrWhiteSpace(request.Code));
        RuleFor(request => request.Code).MaximumLength(TwoFactorRequestLimits.CodeMaxLength);
        RuleFor(request => request.RecoveryCode).MaximumLength(TwoFactorRequestLimits.RecoveryCodeMaxLength);
    }
}

internal sealed class TwoFactorEnableRequestValidator : AbstractValidator<TwoFactorEnableRequest>
{
    public TwoFactorEnableRequestValidator()
    {
        RuleFor(request => request.Code).NotEmpty().MaximumLength(TwoFactorRequestLimits.CodeMaxLength);
    }
}

internal sealed class RegenerateRecoveryCodesRequestValidator : AbstractValidator<RegenerateRecoveryCodesRequest>
{
    public RegenerateRecoveryCodesRequestValidator()
    {
        // The same bound as sign-in: it caps the cost of password hashing.
        RuleFor(request => request.Password).NotEmpty().MaximumLength(LoginRequestValidator.PasswordMaxLength);
        RuleFor(request => request.Code).NotEmpty().MaximumLength(TwoFactorRequestLimits.CodeMaxLength);
    }
}

using FluentValidation;
using LearningPlatform.Application.Identity.Authentication.Login;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.PasswordReset;

/// <summary>
/// Shape of a forgot-password request only (present, bounded length). There is no format rule: an address
/// that matches no account gets the same answer as any other. Messages never echo the value.
/// </summary>
internal sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator()
    {
        RuleFor(request => request.Email).NotEmpty().MaximumLength(AccountLimits.EmailMaxLength);
    }
}

/// <summary>
/// Shape of a reset-password request only. The password policy itself is Identity's (checked by the
/// handler with the account), and the token is checked by the token store; neither is echoed back.
/// </summary>
internal sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    /// <summary>Account tokens are 43 characters; anything far longer is not one.</summary>
    public const int TokenMaxLength = 128;

    public ResetPasswordRequestValidator()
    {
        RuleFor(request => request.Token).NotEmpty().MaximumLength(TokenMaxLength);

        // The same bound as sign-in: it caps the cost of password hashing.
        RuleFor(request => request.NewPassword).NotEmpty().MaximumLength(LoginRequestValidator.PasswordMaxLength);
    }
}

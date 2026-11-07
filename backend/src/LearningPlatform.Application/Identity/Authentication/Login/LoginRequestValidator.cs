using FluentValidation;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Authentication.Login;

/// <summary>
/// Shape of a sign-in request only: both fields present and of bounded length (the bound also caps the
/// cost of password hashing). There is no email-format rule, so every real attempt is answered with the
/// same generic failure. Messages never echo the values.
/// </summary>
internal sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public const int PasswordMaxLength = 512;

    public LoginRequestValidator()
    {
        RuleFor(request => request.Email).NotEmpty().MaximumLength(AccountLimits.EmailMaxLength);
        RuleFor(request => request.Password).NotEmpty().MaximumLength(PasswordMaxLength);
    }
}

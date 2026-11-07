using FluentValidation;
using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Bootstrap.BootstrapSuperAdmin;

/// <summary>
/// Shape of the bootstrap configuration. The password policy itself is checked by Identity (D15),
/// the only place it is defined. Messages never echo the values.
/// </summary>
internal sealed class BootstrapSuperAdminCommandValidator : AbstractValidator<BootstrapSuperAdminCommand>
{
    public BootstrapSuperAdminCommandValidator()
    {
        RuleFor(command => command.Email)
            .NotEmpty().WithName("Bootstrap:SuperAdmin:Email")
            .MaximumLength(AccountLimits.EmailMaxLength)
            .EmailAddress();

        RuleFor(command => command.FullName)
            .NotEmpty().WithName("Bootstrap:SuperAdmin:FullName")
            .MaximumLength(AccountLimits.FullNameMaxLength);

        RuleFor(command => command.Password)
            .NotEmpty().WithName("Bootstrap:SuperAdmin:Password");

        RuleFor(command => command.PreferredLanguage)
            .Must(SupportedLanguages.IsSupported)
            .When(command => !string.IsNullOrWhiteSpace(command.PreferredLanguage))
            .WithName("Bootstrap:SuperAdmin:PreferredLanguage")
            .WithMessage("'{PropertyName}' must be one of the supported languages (bn, en).");
    }
}

using FluentValidation;
using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Application.Identity.Authentication.Login;
using LearningPlatform.Application.Identity.PasswordReset;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Invitations;

/// <summary>
/// Shape of an invitation: a valid address, a name, an optional supported language and a known account type.
/// Who may create which type is <see cref="InvitationPolicy"/>'s decision (403), not the validator's. Messages are
/// FluentValidation's built-in, localized texts and never echo the values.
/// </summary>
internal sealed class CreateInvitationRequestValidator : AbstractValidator<CreateInvitationRequest>
{
    public CreateInvitationRequestValidator()
    {
        RuleFor(request => request.Email).NotEmpty().MaximumLength(AccountLimits.EmailMaxLength).EmailAddress();
        RuleFor(request => request.FullName)
            .NotEmpty()
            .MaximumLength(AccountLimits.FullNameMaxLength)
            .Must(name => name is null || !name.Any(char.IsControl));
        RuleFor(request => request.PreferredLanguage)
            .Must(SupportedLanguages.IsSupported)
            .When(request => request.PreferredLanguage is not null);
        RuleFor(request => request.Type).NotEmpty().Must(InvitationTypes.IsKnown);
    }
}

/// <summary>Shape of an acceptance only; the password policy is Identity's and the token is the token store's.</summary>
internal sealed class AcceptInvitationRequestValidator : AbstractValidator<AcceptInvitationRequest>
{
    public AcceptInvitationRequestValidator()
    {
        RuleFor(request => request.Token).NotEmpty().MaximumLength(ResetPasswordRequestValidator.TokenMaxLength);

        // The same bound as sign-in: it caps the cost of password hashing.
        RuleFor(request => request.Password).NotEmpty().MaximumLength(LoginRequestValidator.PasswordMaxLength);
    }
}

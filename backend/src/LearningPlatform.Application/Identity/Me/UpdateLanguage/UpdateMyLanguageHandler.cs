using FluentValidation;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;

namespace LearningPlatform.Application.Identity.Me.UpdateLanguage;

/// <summary>
/// <c>PUT /api/v1/me/language</c> (S1.3f, decision S1-H): stores the signed-in user's own interface
/// language. The user is always the session's user (<see cref="ICurrentUser"/>); no id is accepted from
/// the client. <c>null</c> follows the platform default. Only enabled languages are accepted. The language
/// never affects authorization.
/// </summary>
public sealed class UpdateMyLanguageHandler(
    ITransactionRunner transactions,
    IUserAccountService accounts,
    ICurrentUser currentUser,
    ILocalizationSettingsReader localization)
{
    public async Task<Result<LanguagePreferenceResponse>> HandleAsync(string? language, CancellationToken cancellationToken = default)
    {
        if (currentUser.UserId is not { } userId)
        {
            return Error.Unauthorized(ErrorCodes.Unauthenticated, "Sign in to continue.");
        }

        var settings = await localization.GetAsync(cancellationToken);
        if (language is not null && !settings.Languages.Any(l => string.Equals(l.Code, language, StringComparison.Ordinal)))
        {
            // Normally caught by the request validator; also guards against a language disabled meanwhile.
            return Error.Validation(ErrorCodes.ValidationFailed, "The language is not available.");
        }

        var updated = await transactions.ExecuteAsync(token => accounts.SetPreferredLanguageAsync(userId, language, token), cancellationToken);
        if (!updated)
        {
            return Error.Unauthorized(ErrorCodes.Unauthenticated, "Sign in to continue.");
        }

        return new LanguagePreferenceResponse(language, language ?? settings.DefaultLanguage);
    }
}

/// <summary>The language must be one of the enabled languages (exact code), or <c>null</c>.</summary>
internal sealed class UpdateLanguageRequestValidator : AbstractValidator<UpdateLanguageRequest>
{
    public UpdateLanguageRequestValidator(ILocalizationSettingsReader localization)
    {
        RuleFor(request => request.Language)
            .MustAsync(async (language, cancellationToken) =>
            {
                var settings = await localization.GetAsync(cancellationToken);
                return settings.Languages.Any(l => string.Equals(l.Code, language, StringComparison.Ordinal));
            })
            .When(request => request.Language is not null)
            .WithMessage("'{PropertyName}' must be an enabled language (bn or en) or null.");
    }
}

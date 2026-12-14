using System.Globalization;
using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Application.Subscription;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Student;

/// <summary>
/// C.2 Student content (owner requirement 2026-11-25; decisions of 2026-12-14): the published learning content of the
/// signed-in Student's approved classes. Two independent checks (BV-4): approved class access (Security's class scope:
/// approved access, an active account, a confirmed email; resolved on every request) and then an active subscription
/// entitlement, except for a free preview. A preview opens only that item's current published text, never its files
/// or any other item. Everything outside the approved classes, unpublished, archived or below a hidden anchor is
/// answered as not found; an in-scope item without an entitlement or a preview is <c>403
/// content.subscription_required</c> with nothing of its text (OB-7 (a)). Never a draft, history, review data or author.
/// </summary>
public sealed class StudentContentHandlers(
    StudentClassScope studentScope,
    ICurrentUser currentUser,
    IAcademicAnchors anchors,
    IContentReadQueries queries,
    ISubscriptionEntitlements entitlements,
    ILocalizationSettingsReader localization)
{
    public const string AccessPreview = "Preview";
    public const string AccessSubscribed = "Subscribed";
    public const string AccessLocked = "Locked";

    /// <summary>The published items of one visible anchor of an approved class, oldest first, each with its access.</summary>
    public async Task<Result<PagedResponse<StudentContentItemResponse>>> ListAsync(StudentContentListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (approved.Count == 0)
        {
            return ContentErrors.AnchorNotFound;
        }

        ContentWorkflowPolicy.TryParseAnchorKind(request.AnchorKind, out var anchorKind);
        var anchorId = request.AnchorId!.Value;
        var nodeKind = ContentWorkflowPolicy.NodeKindOf(anchorKind);
        // The anchor must be in an approved class and visible now (an L1 node with every ancestor Published, edition Active).
        if (await anchors.LocateAsync(nodeKind, anchorId, cancellationToken) is not { } location
            || !approved.Contains(location.ClassId)
            || await anchors.CheckPublishableAsync(nodeKind, anchorId, cancellationToken) != AnchorPublishability.Publishable)
        {
            return ContentErrors.AnchorNotFound;
        }

        var subscribed = await entitlements.HasActiveEntitlementAsync(StudentId, location.ClassId, cancellationToken);
        var languages = await LanguagesAsync(cancellationToken);
        var (items, total) = await queries.ListPublishedAsync(anchorKind, anchorId, request.Page, request.PageSize, cancellationToken);
        return new PagedResponse<StudentContentItemResponse>(
            items.Select(row =>
            {
                var title = Choose(row.Titles.Select(text => (text.LanguageCode, text.Title)).ToArray(), languages);
                return new StudentContentItemResponse(
                    row.ItemId,
                    row.ContentType.ToString(),
                    row.AnchorKind.ToString(),
                    row.AnchorId,
                    AccessOf(subscribed, row.IsPreview),
                    new StudentContentTitleResponse(title.Text, title.Language, title.Language != languages.Interface));
            }).ToArray(),
            request.Page,
            request.PageSize,
            total);
    }

    /// <summary>
    /// The published text of one item, in the language shown, when the Student may read it (a preview, or covered by an
    /// entitlement). Not visible or outside the approved classes: <c>404 content.item.not_found</c>; locked: <c>403
    /// content.subscription_required</c>.
    /// </summary>
    public async Task<Result<StudentContentItemDetailResponse>> GetAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (approved.Count == 0)
        {
            return ContentErrors.ItemNotFound;
        }

        if (await queries.GetVisiblePublishedAsync(itemId, cancellationToken) is not { } published || !approved.Contains(published.ClassId))
        {
            return ContentErrors.ItemNotFound;
        }

        var access = AccessOf(await entitlements.HasActiveEntitlementAsync(StudentId, published.ClassId, cancellationToken), published.IsPreview);
        if (access == AccessLocked)
        {
            return ContentErrors.SubscriptionRequired;
        }

        var languages = await LanguagesAsync(cancellationToken);
        var chosen = Choose(published.Translations.Select(text => (text.LanguageCode, text.Title)).ToArray(), languages);
        var text = published.Translations.First(candidate => candidate.LanguageCode == chosen.Language);
        return new StudentContentItemDetailResponse(
            published.ItemId,
            published.ContentType.ToString(),
            published.AnchorKind.ToString(),
            published.AnchorId,
            published.ClassId,
            access,
            text.Title,
            text.Body,
            text.LanguageCode,
            text.LanguageCode != languages.Interface,
            published.PublishedAt);
    }

    /// <summary>An entitlement covers everything of the class; otherwise only a preview is readable.</summary>
    internal static string AccessOf(bool subscribed, bool isPreview) =>
        subscribed ? AccessSubscribed : isPreview ? AccessPreview : AccessLocked;

    /// <summary>The interface language, else the platform default, else the first language in ordinal order.</summary>
    internal static (string Language, string Text) Choose(IReadOnlyList<(string Language, string Text)> texts, (string Interface, string Default) languages)
    {
        foreach (var language in new[] { languages.Interface, languages.Default })
        {
            var match = texts.FirstOrDefault(text => text.Language == language);
            if (match.Text is not null)
            {
                return match;
            }
        }

        // A published version always has a text (C1); an empty list would be a broken invariant, reported as such.
        return texts.OrderBy(text => text.Language, StringComparer.Ordinal).FirstOrDefault() is { Text: not null } first
            ? first
            : throw new InvalidOperationException("A published content version has no translation.");
    }

    private Guid StudentId => currentUser.UserId ?? Guid.Empty;

    private async Task<(string Interface, string Default)> LanguagesAsync(CancellationToken cancellationToken) =>
        (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, (await localization.GetAsync(cancellationToken)).DefaultLanguage);
}

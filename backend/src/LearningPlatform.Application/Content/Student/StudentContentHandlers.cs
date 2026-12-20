using System.Globalization;
using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Application.Content.Assets;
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
/// L2.1: lessons come in the authors' order with their kind; the files of the published version are listed and
/// served only with <c>Subscribed</c> access (both checks), never for a preview (OB-7) and never another version's.
/// L3.2b-1: published video lessons are listed and read too (title and description); a video is never a preview
/// (OB-7 (b)), whatever its designation, so it opens only with <c>Subscribed</c> access. Playback is
/// <see cref="StudentVideoPlaybackHandlers"/>.
/// </summary>
public sealed class StudentContentHandlers(
    StudentClassScope studentScope,
    ICurrentUser currentUser,
    IAcademicAnchors anchors,
    IContentReadQueries queries,
    ISubscriptionEntitlements entitlements,
    ILocalizationSettingsReader localization,
    IContentAssetRepository assets,
    IFileStore store)
{
    public const string AccessPreview = "Preview";
    public const string AccessSubscribed = "Subscribed";
    public const string AccessLocked = "Locked";

    /// <summary>The published items of one visible anchor of an approved class, in the authors' order, each with its access and kind.</summary>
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
                    ItemAccessOf(subscribed, row.ContentType, row.IsPreview),
                    new StudentContentTitleResponse(title.Text, title.Language, title.Language != languages.Interface),
                    row.Kind.ToString());
            }).ToArray(),
            request.Page,
            request.PageSize,
            total);
    }

    /// <summary>
    /// The published text of one item, in the language shown, when the Student may read it (a preview, or covered by an
    /// entitlement). Not visible or outside the approved classes: <c>404 content.item.not_found</c>; locked: <c>403
    /// content.subscription_required</c>. With <c>Subscribed</c> access only, the published version's file metadata.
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

        var access = ItemAccessOf(
            await entitlements.HasActiveEntitlementAsync(StudentId, published.ClassId, cancellationToken), published.ContentType, published.IsPreview);
        if (access == AccessLocked)
        {
            return ContentErrors.SubscriptionRequired;
        }

        var languages = await LanguagesAsync(cancellationToken);
        var chosen = Choose(published.Translations.Select(text => (text.LanguageCode, text.Title)).ToArray(), languages);
        var text = published.Translations.First(candidate => candidate.LanguageCode == chosen.Language);
        // OB-7 (b): a preview opens the text only; files need the entitlement too. Only the published version's files.
        var files = access == AccessSubscribed
            ? (await assets.ListForVersionsAsync([published.VersionId], cancellationToken)).Select(ToFile).ToArray()
            : [];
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
            published.PublishedAt,
            published.Kind.ToString(),
            files);
    }

    /// <summary>
    /// L2.1: opens one file of a lesson's published version for streaming (the caller disposes the stream), in the order
    /// of the reads: the lesson visible in an approved class (else <c>404 content.item.not_found</c>), then an active
    /// entitlement (else <c>403 content.subscription_required</c>, for a preview too: OB-7), then a file of the published
    /// version (else <c>404 content.asset.not_found</c>; never a file of another version). <c>503</c> when storage is down.
    /// </summary>
    public async Task<Result<ContentAssetDownload>> OpenFileAsync(Guid itemId, Guid assetId, CancellationToken cancellationToken = default)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (approved.Count == 0
            || await queries.GetVisiblePublishedAsync(itemId, cancellationToken) is not { } published
            || !approved.Contains(published.ClassId))
        {
            return ContentErrors.ItemNotFound;
        }

        if (!await entitlements.HasActiveEntitlementAsync(StudentId, published.ClassId, cancellationToken))
        {
            return ContentErrors.SubscriptionRequired;
        }

        if (await assets.FindAsync(published.VersionId, assetId, cancellationToken) is not { } asset)
        {
            return ContentErrors.AssetNotFound;
        }

        Stream? stream;
        try
        {
            stream = await store.OpenReadAsync(asset.StorageKey, cancellationToken);
        }
        catch (FileStoreUnavailableException)
        {
            return ContentErrors.AssetStorageUnavailable;
        }

        // A recorded file whose object is missing is an integrity failure (the store logs it); it is never served.
        return stream is null ? ContentErrors.AssetNotFound : new ContentAssetDownload(asset, stream);
    }

    /// <summary>A file as a Student sees it: no digest, storage key, uploader or version.</summary>
    private static StudentContentFileResponse ToFile(ContentAssetRow asset) => new(asset.Id, asset.Kind.ToString(), asset.FileName, asset.SizeBytes);

    /// <summary>An entitlement covers everything of the class; otherwise only a preview is readable.</summary>
    internal static string AccessOf(bool subscribed, bool isPreview) =>
        subscribed ? AccessSubscribed : isPreview ? AccessPreview : AccessLocked;

    /// <summary>
    /// The access of a published lesson: <see cref="AccessOf"/>, except that a video lesson is never a preview (OB-7 (b),
    /// L3.2b-1): the designation never unlocks a video, even if one were stored.
    /// </summary>
    internal static string ItemAccessOf(bool subscribed, ContentType contentType, bool isPreview) =>
        AccessOf(subscribed, isPreview && contentType != ContentType.Video);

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

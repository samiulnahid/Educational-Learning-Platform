using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Assets;

/// <summary>
/// Files attached to content versions (OB-61). The same rules as the version's text apply:
/// <list type="bullet">
/// <item><b>Scope:</b> an item outside the caller's class scope, and a version the caller may not see (the C0 read
/// rule), are answered as not found (404), like a missing one.</item>
/// <item><b>Writes</b> (upload, delete) need <c>content.author</c> (checked by the endpoint), only the version's author,
/// and only while the version is a Draft; the database enforces the Draft rule again. They run in the content write path
/// (class lock, then item lock) with one audit event in the same transaction.</item>
/// <item><b>Reads</b> need any content permission (403 otherwise).</item>
/// <item><b>Files</b> are streamed: the upload is checked while it is written to private storage (signature, size,
/// empty) under a new server-generated key, and only then recorded. The authorization is checked before any byte is
/// read and again, under the locks, before the row is inserted. A refused or failed upload leaves no row and its stored
/// object is removed.</item>
/// </list>
/// </summary>
public sealed class ContentAssetHandlers(
    ContentCommands commands,
    IContentAssetRepository assets,
    IFileStore store,
    ContentAccess access,
    IAuditLog auditLog,
    TimeProvider timeProvider)
{
    /// <summary>Stores <paramref name="content"/> as a new asset of the caller's own Draft.</summary>
    public async Task<Result<ContentAssetResponse>> UploadAsync(
        Guid itemId, Guid versionId, string? fileName, Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        // Authorization and state first, before any byte of the file is read (a short transaction: the locks are not
        // held while the file streams).
        var allowed = await commands.RunAsync<bool>(itemId, (context, token) => CheckCanAddAsync(context, versionId, token), timeProvider, cancellationToken);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        var name = ContentAssetFiles.SanitizeFileName(fileName);
        if (name is null || ContentAssetFiles.KindFromExtension(name) is not { } kind)
        {
            return ContentErrors.AssetUnsupportedType;
        }

        var assetId = Guid.CreateVersion7();
        var key = StorageKeys.ContentAsset(assetId);
        await using var upload = new ContentUploadStream(content, kind);
        try
        {
            await store.WriteAsync(key, upload, cancellationToken);
        }
        catch (ContentUploadRejectedException rejected)
        {
            return rejected.Reason switch
            {
                ContentUploadRejection.TooLarge => ContentErrors.AssetTooLarge,
                ContentUploadRejection.Empty => ContentErrors.AssetInvalidUpload,
                _ => ContentErrors.AssetUnsupportedType,
            };
        }
        catch (FileStoreUnavailableException)
        {
            return ContentErrors.AssetStorageUnavailable;
        }
        catch (IOException)
        {
            // The request body could not be read to its end (a truncated multipart body, a client that went away).
            // Storage-side failures never get here: the store reports them as FileStoreUnavailableException.
            return ContentErrors.AssetInvalidUpload;
        }

        var asset = new NewContentAsset(assetId, versionId, kind, name, upload.Length64, upload.Sha256, key, access.UserId, timeProvider.GetUtcNow());
        Result<bool> recorded;
        try
        {
            recorded = await commands.RunAsync<bool>(itemId, async (context, token) =>
            {
                // Again under the item lock: concurrent uploads to the same item are serialized here, so the
                // per-version limit holds.
                var check = await CheckCanAddAsync(context, versionId, token);
                if (check.IsFailure)
                {
                    return check;
                }

                await assets.InsertAsync(asset, token);
                var version = context.Version(versionId)!;
                auditLog.Record(ContentAudit.Version(ContentAuditEvents.AssetUploaded, context.Item, version.Id, version.Number, access.Role,
                    new Dictionary<string, object?>
                    {
                        ["assetId"] = asset.Id,
                        ["kind"] = asset.Kind.ToString(),
                        ["sizeBytes"] = asset.SizeBytes,
                        ["sha256"] = Convert.ToHexStringLower(asset.Sha256),
                    }));
                return true;
            }, timeProvider, cancellationToken);
        }
        catch
        {
            await RemoveQuietlyAsync(key);
            throw;
        }

        if (recorded.IsFailure)
        {
            await RemoveQuietlyAsync(key);
            return recorded.Error!;
        }

        return ToResponse(new ContentAssetRow(asset.Id, asset.VersionId, asset.Kind, asset.FileName, asset.SizeBytes, asset.Sha256, asset.StorageKey, asset.CreatedBy, asset.CreatedAt));
    }

    /// <summary>The assets of a version the caller may see.</summary>
    public async Task<Result<PagedResponse<ContentAssetResponse>>> ListAsync(
        Guid itemId, Guid versionId, ContentAssetListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var readable = await CheckReadableAsync(itemId, versionId, null, cancellationToken);
        if (readable.IsFailure)
        {
            return readable.Error!;
        }

        var (rows, total) = await assets.ListAsync(versionId, request.Page, request.PageSize, cancellationToken);
        return new PagedResponse<ContentAssetResponse>(rows.Select(ToResponse).ToArray(), request.Page, request.PageSize, total);
    }

    /// <summary>Opens one asset of a version the caller may see, for streaming. The caller disposes the stream.</summary>
    public async Task<Result<ContentAssetDownload>> OpenAsync(Guid itemId, Guid versionId, Guid assetId, CancellationToken cancellationToken = default)
    {
        var readable = await CheckReadableAsync(itemId, versionId, assetId, cancellationToken);
        if (readable.IsFailure)
        {
            return readable.Error!;
        }

        var asset = readable.Value.Asset!;
        Stream? stream;
        try
        {
            stream = await store.OpenReadAsync(asset.StorageKey, cancellationToken);
        }
        catch (FileStoreUnavailableException)
        {
            return ContentErrors.AssetStorageUnavailable;
        }

        // A recorded asset whose object is missing is an integrity failure (the store logs it); it is never served.
        return stream is null ? ContentErrors.AssetNotFound : new ContentAssetDownload(asset, stream);
    }

    /// <summary>Removes an asset from the caller's own Draft; the stored object is deleted after the commit.</summary>
    public async Task<Result<bool>> DeleteAsync(Guid itemId, Guid versionId, Guid assetId, CancellationToken cancellationToken = default)
    {
        string? key = null;
        var result = await commands.RunAsync<bool>(itemId, async (context, token) =>
        {
            var check = CheckOwnDraft(context, versionId);
            if (check.IsFailure)
            {
                return check;
            }

            if (await assets.FindAsync(versionId, assetId, token) is not { } asset)
            {
                return ContentErrors.AssetNotFound;
            }

            await assets.DeleteAsync(asset.Id, token);
            var version = context.Version(versionId)!;
            auditLog.Record(ContentAudit.Version(ContentAuditEvents.AssetDeleted, context.Item, version.Id, version.Number, access.Role,
                new Dictionary<string, object?> { ["assetId"] = asset.Id, ["kind"] = asset.Kind.ToString(), ["sizeBytes"] = asset.SizeBytes }));
            key = asset.StorageKey;
            return true;
        }, timeProvider, cancellationToken);

        if (result.IsSuccess && key is not null)
        {
            // The row is gone (committed), so nothing references the object; a failed delete leaves an unreferenced
            // object, never a reference to a missing one.
            await RemoveQuietlyAsync(key);
        }

        return result;
    }

    public static ContentAssetResponse ToResponse(ContentAssetRow asset) =>
        new(asset.Id, asset.VersionId, asset.Kind.ToString(), asset.FileName, asset.SizeBytes, Convert.ToHexStringLower(asset.Sha256), asset.CreatedBy, asset.CreatedAt);

    /// <summary>The caller's own Draft with room for one more file (<see cref="ContentAssetFiles.MaxPerVersion"/>).</summary>
    private async Task<Result<bool>> CheckCanAddAsync(ContentWriteContext context, Guid versionId, CancellationToken token)
    {
        var check = CheckOwnDraft(context, versionId);
        if (check.IsFailure)
        {
            return check;
        }

        return await assets.CountAsync(versionId, token) >= ContentAssetFiles.MaxPerVersion ? ContentErrors.AssetLimitReached : true;
    }

    /// <summary>The caller's own Draft of this item (404 when not visible, like a missing version).</summary>
    private Result<bool> CheckOwnDraft(ContentWriteContext context, Guid versionId)
    {
        if (context.Version(versionId) is not { } version
            || !ContentWorkflowPolicy.CanSee(version.State, version.SubmittedAt is not null, version.AuthorId, access.Viewer))
        {
            return ContentErrors.VersionNotFound;
        }

        if (version.AuthorId != access.UserId)
        {
            return ContentErrors.AuthorOnly;
        }

        return version.State == ContentVersionState.Draft ? true : ContentErrors.VersionNotEditable;
    }

    /// <summary>
    /// Any content permission (403), then, in the order of the write path: the item, inside the caller's class scope
    /// (a missing item and one outside the scope answer alike, 404 item); the version, visible to the caller (404
    /// version); with an asset id, that asset of the version (404 asset).
    /// </summary>
    private async Task<Result<ContentAssetAccessRow>> CheckReadableAsync(Guid itemId, Guid versionId, Guid? assetId, CancellationToken cancellationToken)
    {
        if (!access.HasAnyContentPermission)
        {
            return ContentErrors.Forbidden;
        }

        var row = await assets.FindForReadAsync(itemId, versionId, assetId, cancellationToken);
        if (row is null || !await access.CanAccessClassAsync(row.ClassId, cancellationToken))
        {
            return ContentErrors.ItemNotFound;
        }

        if (row.Version is not { } version || !ContentWorkflowPolicy.CanSee(version.State, version.WasSubmitted, version.AuthorId, access.Viewer))
        {
            return ContentErrors.VersionNotFound;
        }

        return assetId is null || row.Asset is not null ? row : ContentErrors.AssetNotFound;
    }

    private Task RemoveQuietlyAsync(string key) => ContentAssetCleanup.RemoveQuietlyAsync(store, [key]);
}

/// <summary>An asset and its open content stream (the caller disposes it).</summary>
public sealed record ContentAssetDownload(ContentAssetRow Asset, Stream Content);

using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Application.Content.Assets.Objects;

namespace LearningPlatform.Application.Content.Assets;

/// <summary>
/// Stores a reserved upload's object, with an explicit storage-write boundary (OB-61 review fix M1, owner decision
/// 2026-12-10: the boundary is the call of <see cref="IFileStore.WriteAsync"/>).
/// <list type="number">
/// <item><b>Before the boundary</b>, nothing has been handed to the store: the leading bytes are read and checked
/// (<see cref="ContentUploadStream.CheckSignatureAsync"/>). An empty body, a wrong signature, or a read that fails, is
/// abandoned at the body stage limit, or is cancelled (the client went away, the deadline) provably stored nothing, so
/// the reservation is retired at once (a tombstone, no cleanup delete first).</item>
/// <item><b>From the boundary on</b>, the store may have written something whatever happens (an oversized body, a
/// failed read, a storage failure, a cancellation): the reservation is NEVER retired; the object stays tracked and is
/// cleaned up after the reservation expires, or quarantined when the store found different content.</item>
/// </list>
/// </summary>
public static class ContentUploadWrite
{
    /// <summary>Writes the upload under <paramref name="key"/>; <c>null</c> on success, otherwise the error to answer.</summary>
    public static async Task<Error?> WriteAsync(
        IFileStore store, IContentAssetObjects objects, string key, ContentUploadStream upload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(upload);

        // 1. Before the boundary: the store has not been called.
        Error? refused;
        try
        {
            await upload.CheckSignatureAsync(cancellationToken);
            refused = null;
        }
        catch (ContentUploadRejectedException rejected)
        {
            refused = Refusal(rejected);
        }
        catch (Exception exception) when (exception is ContentStageTimeoutException or IOException)
        {
            refused = ContentErrors.AssetInvalidUpload;
        }
        catch (OperationCanceledException)
        {
            await objects.TryRetireUnwrittenAsync(key);
            throw;
        }

        if (refused is not null)
        {
            await objects.TryRetireUnwrittenAsync(key);
            return refused;
        }

        // 2. The storage-write boundary: from here on the reservation is never retired.
        try
        {
            await store.WriteAsync(key, upload, cancellationToken);
            return null;
        }
        catch (ContentUploadRejectedException rejected)
        {
            return Refusal(rejected);
        }
        catch (ContentStageTimeoutException)
        {
            // The body did not arrive within its stage limit.
            return ContentErrors.AssetInvalidUpload;
        }
        catch (FileStoreConflictException)
        {
            // Different content under the new key: never deleted automatically.
            await objects.TryQuarantineAsync(key);
            return ContentErrors.AssetStorageUnavailable;
        }
        catch (FileStoreUnavailableException)
        {
            // The object may still have been stored: it stays tracked and is cleaned up after the reservation expires.
            return ContentErrors.AssetStorageUnavailable;
        }
        catch (IOException)
        {
            // The request body could not be read to its end (a truncated multipart body, a client that went away).
            // Storage-side failures never get here: the store reports them as FileStoreUnavailableException.
            return ContentErrors.AssetInvalidUpload;
        }
    }

    private static Error Refusal(ContentUploadRejectedException rejected) => rejected.Reason switch
    {
        ContentUploadRejection.TooLarge => ContentErrors.AssetTooLarge,
        ContentUploadRejection.Empty => ContentErrors.AssetInvalidUpload,
        _ => ContentErrors.AssetUnsupportedType,
    };
}

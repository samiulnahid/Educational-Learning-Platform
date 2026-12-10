using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.API.Common.Uploads;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Assets;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace LearningPlatform.API.Controllers.V1.Content;

/// <summary>
/// Files attached to a content version (OB-61): PDF, PNG, JPEG and WebP up to 25 MB, in private storage, read only
/// through these endpoints. Upload and delete need <c>content.author</c> and only the version's author may use them,
/// only while the version is a Draft; reads need any content permission and the C0 read rule. Outside the caller's
/// class scope, and for a version the caller may not see, the answer is 404. Writes need a frontend Origin and a CSRF
/// token like every write, and are audited. The file type is detected from the file's bytes and must match its
/// extension; the client's MIME type is ignored. Downloads are always attachments, never cached and never sniffed.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/content/items/{itemId:guid}/versions/{versionId:guid}/assets")]
public sealed class ContentAssetsController : ApiControllerBase
{
    /// <summary>The longest multipart boundary allowed by RFC 2046.</summary>
    private const int MaxBoundaryLength = 70;

    /// <summary>The request limit: the file limit plus room for the multipart framing.</summary>
    private const long MaxRequestBytes = ContentAssetFiles.MaxSizeBytes + (64 * 1024);

    /// <summary>
    /// Uploads one file to the caller's own Draft: <c>multipart/form-data</c> with exactly one file part named
    /// <c>file</c>. The body is streamed to storage and checked on the way; nothing is buffered whole.
    /// </summary>
    [HttpPost]
    [RequirePermission(Permissions.ContentAuthor)]
    [RequestSizeLimit(MaxRequestBytes)]
    [StreamedUpload]
    [ProducesResponseType<ContentAssetResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ContentAssetResponse>> Upload(
        Guid itemId, Guid versionId, [FromServices] ContentAssetHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (!TryGetBoundary(Request.ContentType, out var boundary))
        {
            return LocalizedProblem(ContentErrors.AssetInvalidUpload);
        }

        var reader = new MultipartReader(boundary, Request.Body) { HeadersCountLimit = 8, HeadersLengthLimit = 4 * 1024 };
        MultipartSection? section;
        try
        {
            section = await reader.ReadNextSectionAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            // Malformed or truncated multipart framing.
            return LocalizedProblem(ContentErrors.AssetInvalidUpload);
        }

        if (section is null
            || !ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition)
            || !disposition.DispositionType.Equals("form-data", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(HeaderUtilities.RemoveQuotes(disposition.Name).Value, "file", StringComparison.Ordinal)
            || !disposition.IsFileDisposition())
        {
            return LocalizedProblem(ContentErrors.AssetInvalidUpload);
        }

        var fileName = disposition.FileNameStar.HasValue ? disposition.FileNameStar.Value : HeaderUtilities.RemoveQuotes(disposition.FileName).Value;
        var result = await handler.UploadAsync(itemId, versionId, fileName, section.Body, cancellationToken);
        return result.IsFailure
            ? LocalizedProblem(result.Error!)
            : CreatedAtAction(nameof(Download), new { itemId, versionId, assetId = result.Value.Id, version = "1" }, result.Value);
    }

    /// <summary>The files of a version the caller may see, oldest first.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResponse<ContentAssetResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<ContentAssetResponse>>> List(
        Guid itemId, Guid versionId, [FromQuery] ContentAssetListRequest request, [FromServices] ContentAssetHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.ListAsync(itemId, versionId, request, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>Streams one file as an attachment (its stored type; never inline, never cached).</summary>
    [HttpGet("{assetId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Download(
        Guid itemId, Guid versionId, Guid assetId, [FromServices] ContentAssetHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.OpenAsync(itemId, versionId, assetId, cancellationToken);
        if (result.IsFailure)
        {
            return LocalizedProblem(result.Error!);
        }

        var asset = result.Value.Asset;
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = asset.FileName }.ToString();
        return new FileStreamResult(result.Value.Content, ContentAssetFiles.MediaType(asset.Kind)) { EnableRangeProcessing = false };
    }

    /// <summary>Removes a file from the caller's own Draft.</summary>
    [HttpDelete("{assetId:guid}")]
    [RequirePermission(Permissions.ContentAuthor)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Delete(
        Guid itemId, Guid versionId, Guid assetId, [FromServices] ContentAssetHandlers handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.DeleteAsync(itemId, versionId, assetId, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : NoContent();
    }

    /// <summary><c>multipart/form-data</c> with a boundary of 1–70 characters.</summary>
    private static bool TryGetBoundary(string? contentType, out string boundary)
    {
        boundary = string.Empty;
        if (!MediaTypeHeaderValue.TryParse(contentType, out var mediaType)
            || !mediaType.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var value = HeaderUtilities.RemoveQuotes(mediaType.Boundary).Value;
        if (string.IsNullOrWhiteSpace(value) || value.Length > MaxBoundaryLength)
        {
            return false;
        }

        boundary = value;
        return true;
    }
}

using System.Globalization;
using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Middleware;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Infrastructure.Video;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.Content;

/// <summary>
/// L3.1, L3.2a, development and tests only: the resumable (tus 1.0.0) upload address of the fake video provider
/// (<see cref="FakeVideoProvider"/>), which exists only in the Development and Testing environments. With any other
/// provider (or none) every request is 404. A real provider's upload address is the provider's own. The token is
/// one-time and unguessable; the upload was created for an exact length when the address was reserved.
/// <list type="bullet">
/// <item><c>HEAD</c> answers <c>Upload-Offset</c> (bytes received so far) and <c>Upload-Length</c>.</item>
/// <item><c>PATCH</c> with <c>Tus-Resumable: 1.0.0</c>, <c>Upload-Offset</c> and <c>application/offset+octet-stream</c>
/// appends a chunk (counted and thrown away) under Cloudflare Stream's chunk rules, and answers the new offset. A wrong
/// offset is <c>409 content.video.upload_offset_mismatch</c>; a bad chunk or header <c>400 content.video.invalid_upload_chunk</c>.
/// The last byte starts processing.</item>
/// </list>
/// Secure like every write: an authenticated <c>content.author</c>, a frontend Origin and a CSRF token (<c>PATCH</c>).
/// The token never reaches a log or an error response: <see cref="SensitiveRouteValueAttribute"/> replaces it with
/// <c>redacted-token</c> in the request path.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/content/video-uploads/fake")]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class FakeVideoUploadsController : ApiControllerBase
{
    private const string TusVersion = "1.0.0";
    private const string OffsetContentType = "application/offset+octet-stream";

    [HttpHead("{token:length(64)}")]
    [SensitiveRouteValue("token")]
    [RequirePermission(Permissions.ContentAuthor)]
    public IActionResult Offset(string token, [FromServices] IVideoProvider provider)
    {
        NoStore();
        if (provider is not FakeVideoProvider fake || fake.UploadState(token) is not { } state)
        {
            return LocalizedProblem(ContentErrors.VideoNotFound);
        }

        Response.Headers["Upload-Offset"] = state.Offset.ToString(CultureInfo.InvariantCulture);
        Response.Headers["Upload-Length"] = state.Length.ToString(CultureInfo.InvariantCulture);
        return Ok();
    }

    [HttpPatch("{token:length(64)}")]
    [SensitiveRouteValue("token")]
    [RequirePermission(Permissions.ContentAuthor)]
    [RequestSizeLimit(VideoUploadLimits.UpperBytes + (64 * 1024))]
    public async Task<IActionResult> Append(string token, [FromServices] IVideoProvider provider, CancellationToken cancellationToken)
    {
        NoStore();
        if (provider is not FakeVideoProvider fake || fake.UploadState(token) is not { } state)
        {
            return LocalizedProblem(ContentErrors.VideoNotFound);
        }

        if (!string.Equals(Request.Headers["Tus-Resumable"], TusVersion, StringComparison.Ordinal)
            || !string.Equals(Request.ContentType, OffsetContentType, StringComparison.OrdinalIgnoreCase)
            || !long.TryParse(Request.Headers["Upload-Offset"], NumberStyles.None, CultureInfo.InvariantCulture, out var offset))
        {
            return LocalizedProblem(ContentErrors.VideoInvalidUploadChunk);
        }

        if (offset != state.Offset)
        {
            return LocalizedProblem(ContentErrors.VideoUploadOffsetMismatch);
        }

        // Read at most one byte past the reserved length, to detect a chunk that overruns it.
        var readLimit = state.Length - state.Offset + 1;
        long count = 0;
        try
        {
            var buffer = new byte[81920];
            int read;
            while (count < readLimit && (read = await Request.Body.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, readLimit - count)), cancellationToken)) > 0)
            {
                count += read;
            }
        }
        catch (IOException)
        {
            return LocalizedProblem(ContentErrors.VideoInvalidUploadChunk);
        }

        switch (fake.Append(token, offset, count))
        {
            case FakeAppendResult.Appended or FakeAppendResult.Completed:
                Response.Headers["Upload-Offset"] = (offset + count).ToString(CultureInfo.InvariantCulture);
                return NoContent();
            case FakeAppendResult.OffsetMismatch:
                return LocalizedProblem(ContentErrors.VideoUploadOffsetMismatch);
            case FakeAppendResult.InvalidChunk:
                return LocalizedProblem(ContentErrors.VideoInvalidUploadChunk);
            default:
                return LocalizedProblem(ContentErrors.VideoNotFound);
        }
    }

    private void NoStore()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Tus-Resumable"] = TusVersion;
    }
}

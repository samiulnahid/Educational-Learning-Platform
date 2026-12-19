using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.API.Common.Middleware;
using LearningPlatform.API.Common.Uploads;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Infrastructure.Video;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace LearningPlatform.API.Controllers.V1.Content;

/// <summary>
/// L3.1, development and tests only: the upload address of the fake video provider (<see cref="FakeVideoProvider"/>),
/// which exists only in the Development and Testing environments. With any other provider (or none) every request is
/// 404. A real provider's upload address is the provider's own. The token is one-time and unguessable; the request is a
/// <c>multipart/form-data</c> with one file part named <c>file</c>, which is counted and thrown away (reading stops one
/// byte over the reservation's limit, which then fails the video as too large). Secure like every write: an
/// authenticated <c>content.author</c>, a frontend Origin and a CSRF token. The token never reaches a log or an error
/// response: <see cref="SensitiveRouteValueAttribute"/> replaces it with <c>redacted-token</c> in the request path.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/content/video-uploads/fake")]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class FakeVideoUploadsController : ApiControllerBase
{
    private const int MaxBoundaryLength = 70;

    [HttpPost("{token:length(64)}")]
    [SensitiveRouteValue("token")]
    [RequirePermission(Permissions.ContentAuthor)]
    [RequestSizeLimit(VideoUploadLimits.UpperBytes + (64 * 1024))]
    [StreamedUpload]
    public async Task<IActionResult> Upload(string token, [FromServices] IVideoProvider provider, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (provider is not FakeVideoProvider fake || fake.UploadReadLimit(token) is not long readLimit)
        {
            return LocalizedProblem(ContentErrors.VideoNotFound);
        }

        var boundary = MediaTypeHeaderValue.TryParse(Request.ContentType, out var mediaType)
                       && mediaType.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase)
            ? HeaderUtilities.RemoveQuotes(mediaType.Boundary).Value
            : null;
        if (string.IsNullOrEmpty(boundary) || boundary.Length > MaxBoundaryLength)
        {
            return LocalizedProblem(ContentErrors.AssetInvalidUpload);
        }

        long size = 0;
        try
        {
            var reader = new MultipartReader(boundary, Request.Body) { HeadersCountLimit = 8, HeadersLengthLimit = 4 * 1024 };
            var section = await reader.ReadNextSectionAsync(cancellationToken);
            if (section is null
                || !ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition)
                || !string.Equals(HeaderUtilities.RemoveQuotes(disposition.Name).Value, "file", StringComparison.Ordinal)
                || !disposition.IsFileDisposition())
            {
                return LocalizedProblem(ContentErrors.AssetInvalidUpload);
            }

            var buffer = new byte[81920];
            int read;
            while (size < readLimit && (read = await section.Body.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, readLimit - size)), cancellationToken)) > 0)
            {
                size += read;
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            return LocalizedProblem(ContentErrors.AssetInvalidUpload);
        }

        if (size == 0)
        {
            return LocalizedProblem(ContentErrors.AssetInvalidUpload);
        }

        return fake.AcceptUpload(token, size) ? NoContent() : LocalizedProblem(ContentErrors.VideoNotFound);
    }
}

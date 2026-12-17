using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Metadata;

namespace LearningPlatform.API.Common.Middleware;

/// <summary>
/// Enforces an endpoint's request-body limit (<c>[RequestSizeLimit]</c>, <see cref="IRequestSizeLimitMetadata"/>) on every
/// server, before anything reads the body (L6.3). Endpoints without the metadata are untouched (Kestrel's global limit
/// applies).
/// <list type="bullet">
/// <item>The server's own per-request limit (<see cref="IHttpMaxRequestBodySizeFeature"/>) is set while it is still writable,
/// so Kestrel enforces it natively.</item>
/// <item>The body is also wrapped in a counting stream that buffers nothing. A declared <c>Content-Length</c> over the
/// limit fails on the first read, before a byte is read. A chunked or unknown-length body fails as soon as it passes the
/// limit, after reading at most one byte more than the limit.</item>
/// </list>
/// Both fail with <see cref="BadHttpRequestException"/> 413, which the global exception handler answers with a
/// ProblemDetails (<c>request.too_large</c>). The body is normally first read by model binding, after authentication,
/// authorization, the Origin and CSRF checks, and before the action runs, so a refused request never reaches a handler,
/// its rate limit or the database. For a form content type, antiforgery validation (<c>CsrfValidationMiddleware</c>) may
/// read the form body before model binding; that read is bounded too, because this middleware runs earlier.
/// </summary>
public sealed class RequestBodyLimitMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize is not long limit)
        {
            await next(context);
            return;
        }

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } serverLimit)
        {
            serverLimit.MaxRequestBodySize = limit;
        }

        var original = context.Request.Body;
        context.Request.Body = new LimitedRequestBodyStream(original, limit, context.Request.ContentLength);
        try
        {
            await next(context);
        }
        finally
        {
            context.Request.Body = original;
        }
    }
}

/// <summary>A read-only view of a request body that fails with 413 once more than <c>limit</c> bytes arrive; it buffers nothing.</summary>
internal sealed class LimitedRequestBodyStream(Stream inner, long limit, long? declaredLength) : Stream
{
    private long _read;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer) => Count(inner.Read(buffer[..Window(buffer.Length)]));

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        Count(await inner.ReadAsync(buffer[..Window(buffer.Length)], cancellationToken));

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <summary>How much may be read now: never more than one byte past the limit, so an oversized body is detected without reading it.</summary>
    private int Window(int requested)
    {
        if (declaredLength > limit || _read > limit)
        {
            throw TooLarge();
        }

        return requested == 0 ? 0 : (int)Math.Min(requested, limit - _read + 1);
    }

    private int Count(int read)
    {
        _read += read;
        return _read > limit ? throw TooLarge() : read;
    }

    private BadHttpRequestException TooLarge() =>
        new($"The request body is larger than the endpoint's limit of {limit} bytes.", StatusCodes.Status413PayloadTooLarge);
}

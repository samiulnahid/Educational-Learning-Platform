using LearningPlatform.Application.Common.Storage;
using Microsoft.Extensions.Logging;

namespace LearningPlatform.Infrastructure.Storage;

/// <summary>
/// <see cref="IFileStore"/> on a private local directory (OB-61: development, tests and single-host setups; the
/// production target is S3-compatible storage). Safety:
/// <list type="bullet">
/// <item>Only keys in the generated format are accepted (<see cref="StorageKeys.IsValid"/>), and the resolved path is
/// checked to lie inside the root, so no key can reach outside it.</item>
/// <item>A write goes to a uniquely named temporary file in the root's <c>.tmp</c> directory and is moved into place
/// only when the whole stream was written; any failure, a rejected upload included, deletes the temporary file. An
/// existing object is never overwritten.</item>
/// <item>All file I/O is asynchronous; files are streamed, never buffered whole.</item>
/// <item>Errors are logged with the key only (never the physical path) and surface as exceptions that the API turns
/// into a generic problem response.</item>
/// </list>
/// </summary>
internal sealed partial class LocalFileStore(string rootPath, ILogger<LocalFileStore> logger) : IFileStore
{
    private const int BufferSize = 81920;
    private readonly string _root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));

    public async Task WriteAsync(string key, Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        var target = Resolve(key);
        var temporaryDirectory = Path.Combine(_root, ".tmp");
        await StorageAsync(key, () =>
        {
            Directory.CreateDirectory(temporaryDirectory);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            return Task.CompletedTask;
        });
        var temporary = Path.Combine(temporaryDirectory, Guid.NewGuid().ToString("N"));
        var buffer = new byte[BufferSize];
        try
        {
            await using (var file = new FileStream(temporary, new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous,
                BufferSize = 0,
            }))
            {
                // Read errors (a rejected upload, a client that went away) propagate unchanged; only storage-side
                // failures become FileStoreUnavailableException.
                int read;
                while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await StorageAsync(key, () => file.WriteAsync(buffer.AsMemory(0, read), cancellationToken).AsTask());
                }

                await StorageAsync(key, () => file.FlushAsync(cancellationToken));
            }

            await StorageAsync(key, () =>
            {
                File.Move(temporary, target, overwrite: false);
                return Task.CompletedTask;
            });
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = Resolve(key);
        try
        {
            Stream stream = new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.Open,
                Access = FileAccess.Read,
                Share = FileShare.Read,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
                BufferSize = BufferSize,
            });
            return Task.FromResult<Stream?>(stream);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            LogMissingObject(logger, key);
            return Task.FromResult<Stream?>(null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogReadFailed(logger, key, exception.GetType().Name);
            throw new FileStoreUnavailableException("Reading from file storage failed.", exception);
        }
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = Resolve(key);
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogDeleteFailed(logger, key, exception.GetType().Name);
            throw;
        }

        return Task.CompletedTask;
    }

    /// <summary>The path of a valid key, guaranteed to be inside the root.</summary>
    private string Resolve(string key)
    {
        if (!StorageKeys.IsValid(key))
        {
            throw new ArgumentException("The storage key is not in the generated format.", nameof(key));
        }

        var path = Path.GetFullPath(Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new ArgumentException("The storage key resolves outside the storage root.", nameof(key));
        }

        return path;
    }

    private async Task StorageAsync(string key, Func<Task> operation)
    {
        try
        {
            await operation();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogWriteFailed(logger, key, exception.GetType().Name);
            throw new FileStoreUnavailableException("Writing to file storage failed.", exception);
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogTemporaryNotDeleted(logger, exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "File storage: writing object {Key} failed ({ExceptionType})")]
    private static partial void LogWriteFailed(ILogger logger, string key, string exceptionType);

    [LoggerMessage(Level = LogLevel.Error, Message = "File storage: reading object {Key} failed ({ExceptionType})")]
    private static partial void LogReadFailed(ILogger logger, string key, string exceptionType);

    [LoggerMessage(Level = LogLevel.Error, Message = "File storage: object {Key} is recorded but missing")]
    private static partial void LogMissingObject(ILogger logger, string key);

    [LoggerMessage(Level = LogLevel.Warning, Message = "File storage: deleting object {Key} failed ({ExceptionType}); it is unreferenced")]
    private static partial void LogDeleteFailed(ILogger logger, string key, string exceptionType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "File storage: a temporary upload file could not be deleted ({ExceptionType})")]
    private static partial void LogTemporaryNotDeleted(ILogger logger, string exceptionType);
}

/// <summary>The store used when no storage is configured: every operation fails closed (503 at the API).</summary>
internal sealed class UnavailableFileStore : IFileStore
{
    private const string Message = "File storage is not configured.";

    public Task WriteAsync(string key, Stream content, CancellationToken cancellationToken = default) =>
        throw new FileStoreUnavailableException(Message);

    public Task<Stream?> OpenReadAsync(string key, CancellationToken cancellationToken = default) =>
        throw new FileStoreUnavailableException(Message);

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default) =>
        throw new FileStoreUnavailableException(Message);
}

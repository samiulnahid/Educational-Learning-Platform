using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace LearningPlatform.Infrastructure.Caching;

/// <summary>
/// The Redis side of the Student academic browsing cache (C.1b): JSON values with a TTL, read and written over the
/// shared connection. Redis is a cache only: every failure (not connected, timeout, error, unreadable value) is a miss,
/// and the caller reads the database. Nothing here decides what may be cached or who may see it
/// (<see cref="Application.Academic.StudentBrowsing.StudentAcademicCachePolicy"/> and the decorator do).
/// </summary>
internal sealed partial class StudentAcademicCache(
    IConnectionMultiplexer redis,
    IOptions<StudentAcademicCacheOptions> options,
    ILogger<StudentAcademicCache> logger)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.General);

    private StudentAcademicCacheOptions Settings => options.Value;

    /// <summary>
    /// The cached value, or no value on a miss or any Redis or format failure. <see cref="CacheRead{T}.Unavailable"/>
    /// says that Redis itself failed (not connected, timeout, error), so the caller can stop using it for the rest of its
    /// request; an unreadable value is a plain miss.
    /// </summary>
    public async Task<CacheRead<T>> GetAsync<T>(string key, CancellationToken cancellationToken)
        where T : class
    {
        if (!redis.IsConnected)
        {
            return CacheRead<T>.RedisUnavailable;
        }

        try
        {
            var value = await redis.GetDatabase().StringGetAsync(key).WaitAsync(Settings.OperationTimeout, cancellationToken);
            return new CacheRead<T>(value.IsNullOrEmpty ? null : JsonSerializer.Deserialize<T>((byte[])value!, Json), false);
        }
        catch (JsonException ex)
        {
            // An unreadable entry (an older format, a corrupt value): a miss, and the entry is removed.
            LogUnreadable(logger, ex);
            await DeleteQuietlyAsync(key);
            return CacheRead<T>.Miss;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            LogUnavailable(logger, ex.GetType().Name);
            return CacheRead<T>.RedisUnavailable;
        }
    }

    /// <summary>
    /// Stores the value unless it is larger than the limit. Returns <c>false</c> only when Redis itself failed (not
    /// connected, timeout, error); the next read is then a miss.
    /// </summary>
    public async Task<bool> SetAsync<T>(string key, T value, CancellationToken cancellationToken)
    {
        if (!redis.IsConnected)
        {
            return false;
        }

        var bytes = JsonSerializer.SerializeToUtf8Bytes(value, Json);
        if (bytes.Length > Settings.MaxValueBytes)
        {
            return true;
        }

        try
        {
            await redis.GetDatabase().StringSetAsync(key, bytes, Settings.Ttl).WaitAsync(Settings.OperationTimeout, cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            LogUnavailable(logger, ex.GetType().Name);
            return false;
        }
    }

    private async Task DeleteQuietlyAsync(string key)
    {
        try
        {
            await redis.GetDatabase().KeyDeleteAsync(key, CommandFlags.FireAndForget).WaitAsync(Settings.OperationTimeout);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            LogUnavailable(logger, ex.GetType().Name);
        }
    }

    /// <summary>The outcome of a cache read: the value (or none), and whether Redis itself was unavailable.</summary>
    internal readonly record struct CacheRead<T>(T? Value, bool Unavailable)
        where T : class
    {
        public static CacheRead<T> Miss => new(null, false);

        public static CacheRead<T> RedisUnavailable => new(null, true);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Student academic cache entry could not be read; it is ignored and removed.")]
    private static partial void LogUnreadable(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Student academic cache unavailable ({Reason}); the database is read instead.")]
    private static partial void LogUnavailable(ILogger logger, string reason);
}

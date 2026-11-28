using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.Infrastructure.Caching;

/// <summary>
/// Section <c>StudentAcademicCache</c> (C.1b): the Redis cache of Student academic browsing. Off by default: enabling
/// it is an explicit per-environment decision after measurement. Validated at startup.
/// </summary>
public sealed class StudentAcademicCacheOptions
{
    public const string SectionName = "StudentAcademicCache";

    /// <summary>Whether the cache is used. When <c>false</c> nothing is read from or written to Redis for browsing.</summary>
    public bool Enabled { get; set; }

    /// <summary>Lifetime of an entry: Redis memory cleanup only, never a correctness guarantee (the generation token is).</summary>
    public int TtlSeconds { get; set; } = 300;

    /// <summary>The longest wait for one Redis operation; beyond it the request reads the database.</summary>
    public int OperationTimeoutMilliseconds { get; set; } = 250;

    /// <summary>Values larger than this are not cached.</summary>
    public int MaxValueBytes { get; set; } = 512 * 1024;

    internal TimeSpan Ttl => TimeSpan.FromSeconds(TtlSeconds);

    internal TimeSpan OperationTimeout => TimeSpan.FromMilliseconds(OperationTimeoutMilliseconds);

    /// <summary>
    /// Whether the cache is enabled, for the registration decision made before the options pipeline runs. Only an
    /// explicit <c>true</c> enables it; a missing or malformed value leaves it off.
    /// </summary>
    internal static bool IsEnabled(IConfiguration configuration) =>
        bool.TryParse(configuration[$"{SectionName}:{nameof(Enabled)}"], out var enabled) && enabled;

    internal static void Register(IServiceCollection services, IConfiguration configuration) =>
        services.AddOptions<StudentAcademicCacheOptions>()
            .Bind(configuration.GetSection(SectionName))
            .Validate(options => options.TtlSeconds is >= 10 and <= 3600, "StudentAcademicCache:TtlSeconds must be between 10 and 3600.")
            .Validate(options => options.OperationTimeoutMilliseconds is >= 10 and <= 5000, "StudentAcademicCache:OperationTimeoutMilliseconds must be between 10 and 5000.")
            .Validate(options => options.MaxValueBytes is >= 1024 and <= 4 * 1024 * 1024, "StudentAcademicCache:MaxValueBytes must be between 1024 and 4194304.")
            .ValidateOnStart();
}

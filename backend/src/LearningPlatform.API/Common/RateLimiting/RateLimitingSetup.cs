using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using LearningPlatform.API.Common.ErrorHandling;
using LearningPlatform.Application.Content.Student;
using LearningPlatform.Contracts.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace LearningPlatform.API.Common.RateLimiting;

/// <summary>
/// Limits of the built-in, per-instance ASP.NET Core rate limiter (D14, approved D-4), section
/// <c>RateLimiting</c>. Fixed windows, no queueing.
/// </summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>Sign-in requests per client IP: 10 per minute.</summary>
    public FixedWindowLimit Login { get; set; } = new() { PermitLimit = 10, WindowSeconds = 60 };

    /// <summary>Sign-in attempts per normalized email: 5 per 5 minutes.</summary>
    public FixedWindowLimit LoginEmail { get; set; } = new() { PermitLimit = 5, WindowSeconds = 300 };

    /// <summary>CSRF-token requests per client IP: 60 per minute.</summary>
    public FixedWindowLimit Csrf { get; set; } = new() { PermitLimit = 60, WindowSeconds = 60 };

    /// <summary>Refresh requests per client IP: 30 per minute.</summary>
    public FixedWindowLimit Refresh { get; set; } = new() { PermitLimit = 30, WindowSeconds = 60 };

    /// <summary>Sign-out requests per client IP: 20 per minute.</summary>
    public FixedWindowLimit Logout { get; set; } = new() { PermitLimit = 20, WindowSeconds = 60 };

    /// <summary>Language-preference updates per client IP: 20 per minute.</summary>
    public FixedWindowLimit Language { get; set; } = new() { PermitLimit = 20, WindowSeconds = 60 };

    /// <summary>Forgot-password requests per client IP: 5 per 15 minutes (S1.4d).</summary>
    public FixedWindowLimit ForgotPassword { get; set; } = new() { PermitLimit = 5, WindowSeconds = 900 };

    /// <summary>Forgot-password requests per normalized email: 3 per hour (S1.4d).</summary>
    public FixedWindowLimit ForgotPasswordEmail { get; set; } = new() { PermitLimit = 3, WindowSeconds = 3600 };

    /// <summary>Reset-password requests per client IP: 5 per 15 minutes (S1.4d).</summary>
    public FixedWindowLimit ResetPassword { get; set; } = new() { PermitLimit = 5, WindowSeconds = 900 };

    /// <summary>Accept-invitation requests per client IP: 10 per 15 minutes (S1.4e).</summary>
    public FixedWindowLimit AcceptInvitation { get; set; } = new() { PermitLimit = 10, WindowSeconds = 900 };

    /// <summary>Invitation-create requests per client IP: 10 per hour (S1.4e).</summary>
    public FixedWindowLimit InvitationCreate { get; set; } = new() { PermitLimit = 10, WindowSeconds = 3600 };

    /// <summary>Resends per invitation: 3 per hour (S1.4e).</summary>
    public FixedWindowLimit InvitationResend { get; set; } = new() { PermitLimit = 3, WindowSeconds = 3600 };

    /// <summary>Password-change attempts per signed-in user: 5 per 15 minutes (S1.6c).</summary>
    public FixedWindowLimit PasswordChange { get; set; } = new() { PermitLimit = 5, WindowSeconds = 900 };

    /// <summary>
    /// Two-factor requests per client IP (S2.5-6): 10 per minute, like sign-in. One shared policy for verification,
    /// enrollment and recovery-code regeneration; the account lockout counts every wrong code as well.
    /// </summary>
    public FixedWindowLimit TwoFactor { get; set; } = new() { PermitLimit = 10, WindowSeconds = 60 };

    /// <summary>
    /// Test answer saves (MCQ and CQ autosave) per signed-in Student: 120 per minute (L6.3). Generous for debounced
    /// autosave; it stops a client flooding the attempt tables.
    /// </summary>
    public FixedWindowLimit TestAnswerSave { get; set; } = new() { PermitLimit = 120, WindowSeconds = 60 };

    /// <summary>Video playback requests per signed-in Student and video lesson: 5 per minute (L3.2b-1, owner decision P5).</summary>
    public FixedWindowLimit VideoPlaybackPerVideo { get; set; } = new() { PermitLimit = 5, WindowSeconds = 60 };

    /// <summary>Video playback requests per signed-in Student over all video lessons: 20 per minute (L3.2b-1, P5).</summary>
    public FixedWindowLimit VideoPlaybackPerStudent { get; set; } = new() { PermitLimit = 20, WindowSeconds = 60 };

    internal IEnumerable<FixedWindowLimit> All() =>
    [
        Login, LoginEmail, Csrf, Refresh, Logout, Language,
        ForgotPassword, ForgotPasswordEmail, ResetPassword, AcceptInvitation, InvitationCreate, InvitationResend, PasswordChange,
        TwoFactor, TestAnswerSave, VideoPlaybackPerVideo, VideoPlaybackPerStudent,
    ];

    public sealed class FixedWindowLimit
    {
        public int PermitLimit { get; set; }

        public int WindowSeconds { get; set; }

        internal FixedWindowRateLimiterOptions ToOptions() => new()
        {
            PermitLimit = PermitLimit,
            Window = TimeSpan.FromSeconds(WindowSeconds),
            QueueLimit = 0,
            AutoReplenishment = true,
        };
    }
}

/// <summary>
/// Rate limiting (security-zone §8). Endpoint policies partition by client IP (the forwarded client
/// address once trusted proxies are configured). Rejections are <c>429 rate_limit.exceeded</c>
/// ProblemDetails with <c>Retry-After</c>; they look the same whether or not an account exists.
/// Each API instance counts on its own (documented limitation); account lockout is global.
/// </summary>
public static class RateLimitingSetup
{
    public const string LoginPolicy = "login";
    public const string CsrfPolicy = "csrf";
    public const string RefreshPolicy = "refresh";
    public const string LogoutPolicy = "logout";
    public const string LanguagePolicy = "language";
    public const string ForgotPasswordPolicy = "forgot-password";
    public const string ResetPasswordPolicy = "reset-password";
    public const string AcceptInvitationPolicy = "accept-invitation";
    public const string InvitationCreatePolicy = "invitation-create";
    public const string TwoFactorPolicy = "two-factor";

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RateLimitingOptions>()
            .Bind(configuration.GetSection(RateLimitingOptions.SectionName))
            .Validate(
                options => options.All().All(limit => limit is { PermitLimit: > 0, WindowSeconds: > 0 }),
                "RateLimiting limits need a PermitLimit and WindowSeconds greater than 0.")
            .ValidateOnStart();
        services.AddSingleton<LoginEmailRateLimiter>();
        services.AddSingleton<ForgotPasswordEmailRateLimiter>();
        services.AddSingleton<InvitationResendRateLimiter>();
        services.AddSingleton<PasswordChangeRateLimiter>();
        services.AddSingleton<TestAnswerSaveRateLimiter>();
        services.AddSingleton<VideoPlaybackRateLimiter>();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) => WriteRejectionAsync(context.HttpContext, RetryAfter(context.Lease));
        });
        services.AddOptions<RateLimiterOptions>().Configure<IOptions<RateLimitingOptions>>((limiter, settings) =>
        {
            limiter.AddPolicy(LoginPolicy, context => PerClientIp(context, settings.Value.Login));
            limiter.AddPolicy(CsrfPolicy, context => PerClientIp(context, settings.Value.Csrf));
            limiter.AddPolicy(RefreshPolicy, context => PerClientIp(context, settings.Value.Refresh));
            limiter.AddPolicy(LogoutPolicy, context => PerClientIp(context, settings.Value.Logout));
            limiter.AddPolicy(LanguagePolicy, context => PerClientIp(context, settings.Value.Language));

            // Registered now (S1.4c); the endpoints that use them arrive in S1.4d and S1.4e.
            limiter.AddPolicy(ForgotPasswordPolicy, context => PerClientIp(context, settings.Value.ForgotPassword));
            limiter.AddPolicy(ResetPasswordPolicy, context => PerClientIp(context, settings.Value.ResetPassword));
            limiter.AddPolicy(AcceptInvitationPolicy, context => PerClientIp(context, settings.Value.AcceptInvitation));
            limiter.AddPolicy(InvitationCreatePolicy, context => PerClientIp(context, settings.Value.InvitationCreate));
            limiter.AddPolicy(TwoFactorPolicy, context => PerClientIp(context, settings.Value.TwoFactor));
        });

        return services;
    }

    /// <summary>Writes the 429 ProblemDetails (title localized by the enricher) and <c>Retry-After</c>.</summary>
    public static async ValueTask WriteRejectionAsync(HttpContext context, TimeSpan? retryAfter)
    {
        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        if (retryAfter is { } wait)
        {
            context.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        var problem = new ProblemDetails { Status = StatusCodes.Status429TooManyRequests };
        problem.Extensions[ProblemDetailsEnricher.CodeKey] = ErrorCodes.RateLimitExceeded;
        await context.RequestServices.GetRequiredService<IProblemDetailsService>()
            .WriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem });
    }

    private static RateLimitPartition<string> PerClientIp(HttpContext context, RateLimitingOptions.FixedWindowLimit limit) =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => limit.ToOptions());

    private static TimeSpan? RetryAfter(RateLimitLease lease) =>
        lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter) ? retryAfter : null;
}

/// <summary>
/// A per-instance fixed-window limit keyed by a value other than the client IP (an email address, an
/// invitation). Each subclass turns its input into the canonical key itself, so callers cannot split one
/// subject into several buckets. Partitions are keyed by the SHA-256 of that key, so raw keys (addresses)
/// are not kept in memory; the limiters never log.
/// </summary>
public abstract class HashedKeyRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter;

    protected HashedKeyRateLimiter(RateLimitingOptions.FixedWindowLimit limit) =>
        _limiter = PartitionedRateLimiter.Create<string, string>(key => RateLimitPartition.GetFixedWindowLimiter(key, _ => limit.ToOptions()));

    public void Dispose()
    {
        _limiter.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <returns><c>true</c> when the attempt may proceed; otherwise how long to wait, if known.</returns>
    protected bool TryAcquireCanonical(string canonicalKey, out TimeSpan? retryAfter)
    {
        var hashed = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalKey)));
        using var lease = _limiter.AttemptAcquire(hashed);
        retryAfter = lease.TryGetMetadata(MetadataName.RetryAfter, out var wait) ? wait : null;
        return lease.IsAcquired;
    }
}

/// <summary>
/// A limit per email address. The address is normalized here, at the limiter boundary, exactly as accounts
/// are looked up: trimmed, Unicode NFC, then Identity's <see cref="UpperInvariantLookupNormalizer"/> (the
/// normalizer Identity registers; a test keeps the two identical). Case and surrounding-whitespace variants of
/// one address share one bucket, whether or not an account exists. Passing an already normalized address gives
/// the same key. The limiters are singletons, so they use the stateless normalizer directly instead of
/// Identity's scoped <see cref="ILookupNormalizer"/> registration.
/// </summary>
public abstract class EmailRateLimiter(RateLimitingOptions.FixedWindowLimit limit)
    : HashedKeyRateLimiter(limit)
{
    private static readonly UpperInvariantLookupNormalizer Normalizer = new();

    /// <returns><c>true</c> when the attempt may proceed; otherwise how long to wait, if known.</returns>
    public bool TryAcquire(string? email, out TimeSpan? retryAfter) => TryAcquireCanonical(CanonicalKey(email), out retryAfter);

    /// <summary>The canonical form of an address (before hashing).</summary>
    public string CanonicalKey(string? email)
    {
        var trimmed = (email ?? string.Empty).Trim().Normalize(NormalizationForm.FormC);
        return (Normalizer.NormalizeEmail(trimmed) ?? string.Empty).Normalize(NormalizationForm.FormC);
    }
}

/// <summary>The per-email sign-in limit (5 attempts per 5 minutes, per instance).</summary>
public sealed class LoginEmailRateLimiter(IOptions<RateLimitingOptions> options)
    : EmailRateLimiter(options.Value.LoginEmail);

/// <summary>The per-email forgot-password limit (3 per hour, per instance; used from S1.4d).</summary>
public sealed class ForgotPasswordEmailRateLimiter(IOptions<RateLimitingOptions> options)
    : EmailRateLimiter(options.Value.ForgotPasswordEmail);

/// <summary>
/// The per-invitation resend limit (3 per hour, per instance; used from S1.4e). Keyed by the invitation's
/// identifier in its canonical form (no email normalization: the key is an id, not an address).
/// </summary>
public sealed class InvitationResendRateLimiter(IOptions<RateLimitingOptions> options)
    : HashedKeyRateLimiter(options.Value.InvitationResend)
{
    /// <returns><c>true</c> when the resend may proceed; otherwise how long to wait, if known.</returns>
    public bool TryAcquire(Guid invitationId, out TimeSpan? retryAfter) =>
        TryAcquireCanonical(invitationId.ToString("N"), out retryAfter);
}

/// <summary>
/// The per-user password-change limit (5 attempts per 15 minutes, per instance; S1.6c), counting every attempt.
/// Keyed by the signed-in user's id from the session (never an email or other personal data), hashed like every
/// keyed limit. Complements the Identity lockout, which counts wrong current passwords across instances.
/// </summary>
public sealed class PasswordChangeRateLimiter(IOptions<RateLimitingOptions> options)
    : HashedKeyRateLimiter(options.Value.PasswordChange)
{
    /// <returns><c>true</c> when the attempt may proceed; otherwise how long to wait, if known.</returns>
    public bool TryAcquire(Guid userId, out TimeSpan? retryAfter) =>
        TryAcquireCanonical("password-change:" + userId.ToString("N"), out retryAfter);
}

/// <summary>
/// The per-user test answer-save limit (L6.3: 120 per minute, per instance), shared by MCQ saves and CQ autosaves.
/// Keyed by the session's user id (hashed), never personal data. Checked in the endpoint because the rate-limiting
/// middleware runs before authentication.
/// </summary>
public sealed class TestAnswerSaveRateLimiter(IOptions<RateLimitingOptions> options)
    : HashedKeyRateLimiter(options.Value.TestAnswerSave)
{
    /// <returns><c>true</c> when the save may proceed; otherwise how long to wait, if known.</returns>
    public bool TryAcquire(Guid userId, out TimeSpan? retryAfter) =>
        TryAcquireCanonical("test-answer-save:" + userId.ToString("N"), out retryAfter);
}

/// <summary>
/// L3.2b-1 (owner decision P5): the two limits of a Student's video playback requests, per instance, keyed by the
/// session's user id (hashed, never personal data): <see cref="RateLimitingOptions.VideoPlaybackPerStudent"/> over all
/// video lessons, checked first, so every request counts toward it, then
/// <see cref="RateLimitingOptions.VideoPlaybackPerVideo"/> for the requested lesson. Every request counts, whatever its
/// answer (a refused or unknown lesson too), so probing is throttled as well. Checked in the endpoint because the
/// rate-limiting middleware runs before authentication. <see cref="ShouldRecord"/> lets the endpoint record a violation
/// as a security event at most once per Student, rule and window, so a flood cannot flood the audit log.
/// </summary>
public sealed class VideoPlaybackRateLimiter : IDisposable
{
    private readonly KeyedLimiter _perStudent;
    private readonly KeyedLimiter _perVideo;
    private readonly KeyedLimiter _perStudentNotice;
    private readonly KeyedLimiter _perVideoNotice;

    public VideoPlaybackRateLimiter(IOptions<RateLimitingOptions> options)
    {
        var settings = options.Value;
        _perStudent = new KeyedLimiter(settings.VideoPlaybackPerStudent);
        _perVideo = new KeyedLimiter(settings.VideoPlaybackPerVideo);
        _perStudentNotice = new KeyedLimiter(new() { PermitLimit = 1, WindowSeconds = settings.VideoPlaybackPerStudent.WindowSeconds });
        _perVideoNotice = new KeyedLimiter(new() { PermitLimit = 1, WindowSeconds = settings.VideoPlaybackPerVideo.WindowSeconds });
    }

    /// <returns><c>null</c> when the request may proceed; otherwise the limit it went over and how long to wait, if known.</returns>
    public VideoPlaybackRejection? TryAcquire(Guid userId, Guid itemId)
    {
        var student = userId.ToString("N");
        if (!_perStudent.TryAcquire("video-playback:" + student, out var wait))
        {
            return new VideoPlaybackRejection(StudentVideoPlaybackHandlers.RulePerStudent, wait);
        }

        return _perVideo.TryAcquire("video-playback:" + student + ":" + itemId.ToString("N"), out wait)
            ? null
            : new VideoPlaybackRejection(StudentVideoPlaybackHandlers.RulePerVideo, wait);
    }

    /// <summary>Whether this is the Student's first violation of <paramref name="rule"/> in its window (record it then).</summary>
    public bool ShouldRecord(Guid userId, string rule) =>
        (rule == StudentVideoPlaybackHandlers.RulePerStudent ? _perStudentNotice : _perVideoNotice)
            .TryAcquire("video-playback-notice:" + userId.ToString("N"), out _);

    public void Dispose()
    {
        _perStudent.Dispose();
        _perVideo.Dispose();
        _perStudentNotice.Dispose();
        _perVideoNotice.Dispose();
    }

    private sealed class KeyedLimiter(RateLimitingOptions.FixedWindowLimit limit) : HashedKeyRateLimiter(limit)
    {
        public bool TryAcquire(string key, out TimeSpan? retryAfter) => TryAcquireCanonical(key, out retryAfter);
    }
}

/// <summary>A refused playback request: the limit it went over (<c>per_student</c> or <c>per_video</c>) and the wait.</summary>
public sealed record VideoPlaybackRejection(string Rule, TimeSpan? RetryAfter);

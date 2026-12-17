namespace LearningPlatform.Contracts.Common;

/// <summary>
/// Stable, machine-readable error codes returned in <c>ProblemDetails.code</c>.
/// Module-specific codes follow <c>&lt;module&gt;.&lt;entity&gt;.&lt;reason&gt;</c> and live with their module.
/// </summary>
public static class ErrorCodes
{
    public const string ValidationFailed = "validation.failed";
    public const string BadRequest = "request.invalid";
    public const string Unauthenticated = "auth.unauthenticated";
    public const string Forbidden = "auth.forbidden";
    public const string NotFound = "resource.not_found";
    public const string MethodNotAllowed = "request.method_not_allowed";
    public const string PayloadTooLarge = "request.too_large";
    public const string Conflict = "resource.conflict";
    public const string BusinessRuleViolation = "business_rule.violation";
    public const string RateLimitExceeded = "rate_limit.exceeded";
    public const string ServerError = "server.error";
    public const string ServiceUnavailable = "server.unavailable";
}

namespace LearningPlatform.API.Common.Middleware;

/// <summary>
/// Marks a route value of an endpoint as a secret (for example a one-time upload token in the address): the
/// <see cref="SensitiveRouteValueMiddleware"/> replaces it with <c>redacted-{name}</c> in the request path before
/// anything logs or returns the path. Routing has already captured the value, so the endpoint still receives it.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class SensitiveRouteValueAttribute(string name) : Attribute
{
    /// <summary>The route parameter whose value is secret.</summary>
    public string Name { get; } = name;
}

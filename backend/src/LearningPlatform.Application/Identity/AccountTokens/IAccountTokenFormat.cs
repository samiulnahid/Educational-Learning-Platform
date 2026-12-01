namespace LearningPlatform.Application.Identity.AccountTokens;

/// <summary>
/// The format of Identity's opaque one-time account tokens, for other modules (modules talk only through Application
/// interfaces). Identity alone defines that format (security-zone §5.4); a module that carries a token (G1 Email Outbox)
/// checks it here instead of re-implementing or reaching into Identity's internals.
/// </summary>
public interface IAccountTokenFormat
{
    /// <summary>
    /// Whether <paramref name="token"/> is a well-formed account token (exactly the format Identity issues). Fails closed:
    /// <c>null</c>, empty and every malformed value are <c>false</c>. Says nothing about whether the token is valid,
    /// unused or unexpired.
    /// </summary>
    bool IsWellFormed(string? token);
}

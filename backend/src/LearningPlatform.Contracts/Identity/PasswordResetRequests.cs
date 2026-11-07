namespace LearningPlatform.Contracts.Identity;

/// <summary>Body of <c>POST /api/v1/auth/forgot-password</c>.</summary>
/// <param name="Email">The account's email address. The answer is the same whether or not an account exists.</param>
public sealed record ForgotPasswordRequest(string Email);

/// <summary>Body of <c>POST /api/v1/auth/reset-password</c>.</summary>
/// <param name="Token">The token from the reset link (the URL fragment <c>#token=…</c>).</param>
/// <param name="NewPassword">The new password; checked against the password policy.</param>
public sealed record ResetPasswordRequest(string Token, string NewPassword);

namespace LearningPlatform.API.Resources;

/// <summary>
/// Marker type for the error-message resources (<c>ErrorMessages.resx</c> = English,
/// <c>ErrorMessages.bn.resx</c> = Bangla). Keys are <c>&lt;error code&gt;.title</c>/<c>.detail</c>;
/// <c>.framework_title</c> replaces ASP.NET Core's built-in English titles. Error codes never change
/// with the language.
/// </summary>
public sealed class ErrorMessages;

namespace LearningPlatform.Contracts.System;

/// <summary>
/// Basic, non-sensitive information about the running API.
/// </summary>
/// <param name="Name">Service name.</param>
/// <param name="Version">Build version of the API assembly.</param>
/// <param name="ServerTimeUtc">Current server time in UTC.</param>
public sealed record SystemInfoResponse(string Name, string Version, DateTimeOffset ServerTimeUtc);

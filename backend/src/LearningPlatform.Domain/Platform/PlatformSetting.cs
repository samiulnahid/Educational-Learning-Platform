namespace LearningPlatform.Domain.Platform;

/// <summary>
/// A platform-wide setting (Zone 4). <see cref="Value"/> holds a JSON document (stored as <c>jsonb</c>).
/// Keys are listed in <see cref="PlatformSettingKeys"/>.
/// </summary>
public sealed class PlatformSetting
{
    public const int KeyMaxLength = 100;

    private PlatformSetting()
    {
    }

    public PlatformSetting(string key, string jsonValue, DateTimeOffset updatedAt, Guid? updatedBy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(jsonValue);

        Key = key;
        Value = jsonValue;
        UpdatedAt = updatedAt;
        UpdatedBy = updatedBy;
    }

    public string Key { get; private set; } = null!;

    public string Value { get; private set; } = null!;

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The user who last changed the setting; <c>null</c> when set by the system.</summary>
    public Guid? UpdatedBy { get; private set; }
}

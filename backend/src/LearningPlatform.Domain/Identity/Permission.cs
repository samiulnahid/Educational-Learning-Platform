namespace LearningPlatform.Domain.Identity;

/// <summary>
/// One permission of the fixed catalog (security-zone §6, §7; S2.1a). Reference data seeded by migration with
/// fixed ids; the code-defined catalog is the source and a test keeps both identical. Permissions are never placed
/// in the access token. <see cref="IsDelegable"/> says whether SuperAdmin may grant it to AcademicAdmin or
/// Marketing; the database enforces it for every role mapping.
/// </summary>
public sealed class Permission
{
    public const int CodeMaxLength = 100;
    public const int GroupMaxLength = 50;
    public const int DescriptionMaxLength = 200;

    private Permission()
    {
    }

    public Permission(Guid id, string code, string group, bool isDelegable, string description)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("A permission needs a fixed id.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(group);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        if (code.Length > CodeMaxLength || group.Length > GroupMaxLength || description.Length > DescriptionMaxLength)
        {
            throw new ArgumentException("A permission value exceeds its maximum length.");
        }

        Id = id;
        Code = code;
        Group = group;
        IsDelegable = isDelegable;
        Description = description;
    }

    public Guid Id { get; private set; }

    /// <summary>Stable identifier, e.g. <c>users.read</c>. Never a user-facing label.</summary>
    public string Code { get; private set; } = null!;

    /// <summary>Stable group identifier, e.g. <c>users</c>.</summary>
    public string Group { get; private set; } = null!;

    /// <summary>Whether SuperAdmin may grant this permission to AcademicAdmin or Marketing.</summary>
    public bool IsDelegable { get; private set; }

    /// <summary>
    /// Concise technical English description for administrators of the data. The interface shows translated
    /// labels from the message catalogs, never this text.
    /// </summary>
    public string Description { get; private set; } = null!;
}

namespace LearningPlatform.Domain.Identity;

/// <summary>
/// One of the four fixed system roles (security-zone §3.1, decision D12). Reference data seeded by
/// migration: roles are never created, renamed or deleted. Every user has exactly one role
/// (<c>users.role_id</c>, decision D3). Marketing Layer 1/2 is a profile attribute, not a role.
/// </summary>
public sealed class Role
{
    public const int NameMaxLength = 50;
    public const int DescriptionMaxLength = 200;

    private Role()
    {
    }

    public Role(Guid id, string name, string description)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("A role needs a fixed id.", nameof(id));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);

        Id = id;
        Name = name;
        Description = description;
    }

    public Guid Id { get; private set; }

    /// <summary>Stable name used in code and tokens, e.g. <c>SuperAdmin</c>.</summary>
    public string Name { get; private set; } = null!;

    /// <summary>
    /// Internal English description for administrators of the data. The interface shows translated
    /// role names from the message catalogs, never this text.
    /// </summary>
    public string Description { get; private set; } = null!;
}

namespace LearningPlatform.Domain.Common;

/// <summary>
/// Base type for all entities. Identity is a time-ordered UUID v7 generated in the application.
/// </summary>
public abstract class Entity
{
    protected Entity()
    {
        Id = SequentialGuid.NewGuid();
    }

    protected Entity(Guid id)
    {
        Id = id;
    }

    public Guid Id { get; private init; }
}

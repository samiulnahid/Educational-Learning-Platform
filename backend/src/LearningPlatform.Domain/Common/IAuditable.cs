namespace LearningPlatform.Domain.Common;

/// <summary>
/// A persisted type with audit columns (<c>created_*</c>, <c>updated_*</c>). The persistence layer sets
/// them; business code never does. <see cref="AuditableEntity"/> is the usual base; types that cannot
/// derive from it (the Identity user, profiles keyed by user id) implement this interface directly.
/// </summary>
public interface IAuditable
{
    void MarkCreated(DateTimeOffset at, Guid? by);

    void MarkUpdated(DateTimeOffset at, Guid? by);
}

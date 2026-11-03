using LearningPlatform.Domain.Common;

namespace LearningPlatform.UnitTests.Domain.Common;

public sealed class AuditableEntityTests
{
    private sealed class TestEntity : AuditableEntity;

    [Fact]
    public void Constructor_AssignsNonEmptyId()
    {
        var entity = new TestEntity();

        Assert.NotEqual(Guid.Empty, entity.Id);
    }

    [Fact]
    public void MarkCreatedAndMarkUpdated_SetAuditFields()
    {
        var entity = new TestEntity();
        var userId = Guid.NewGuid();
        var created = new DateTimeOffset(2026, 11, 3, 8, 0, 0, TimeSpan.Zero);
        var updated = created.AddMinutes(5);

        entity.MarkCreated(created, userId);
        entity.MarkUpdated(updated, null);

        Assert.Equal(created, entity.CreatedAt);
        Assert.Equal(userId, entity.CreatedBy);
        Assert.Equal(updated, entity.UpdatedAt);
        Assert.Null(entity.UpdatedBy);
    }
}

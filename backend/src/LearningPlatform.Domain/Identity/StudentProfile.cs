using LearningPlatform.Domain.Common;

namespace LearningPlatform.Domain.Identity;

/// <summary>
/// The business profile of a Student account, keyed by the user's id (security-zone §4, §6).
/// S1 creates only the basic profile. The class (<c>class_id</c> → <c>academic.classes</c>) is added
/// in S4 and the referring marketer in S3; Student invitations start in S3.
/// </summary>
public sealed class StudentProfile : IAuditable
{
    private StudentProfile()
    {
    }

    public StudentProfile(Guid userId, Guid createdByUserId)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("A profile belongs to a user.", nameof(userId));
        }

        if (createdByUserId == Guid.Empty)
        {
            throw new ArgumentException("A profile records who created the account.", nameof(createdByUserId));
        }

        UserId = userId;
        CreatedByUserId = createdByUserId;
    }

    public Guid UserId { get; private set; }

    /// <summary>The user whose invitation created the account.</summary>
    public Guid CreatedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset? UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public void MarkCreated(DateTimeOffset at, Guid? by)
    {
        CreatedAt = at;
        CreatedBy = by;
    }

    public void MarkUpdated(DateTimeOffset at, Guid? by)
    {
        UpdatedAt = at;
        UpdatedBy = by;
    }
}

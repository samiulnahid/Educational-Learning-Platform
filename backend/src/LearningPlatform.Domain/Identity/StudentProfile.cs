using LearningPlatform.Domain.Common;

namespace LearningPlatform.Domain.Identity;

/// <summary>
/// The business profile of a Student account, keyed by the user's id (security-zone §4, §6).
/// S1 creates the basic profile; S4.1a adds the <b>declared</b> class (<c>declared_class_id</c> →
/// <c>academic.classes</c>) and S4.1b the optional <b>primary</b> class (one of the approved classes); the referring
/// marketer follows in S3; Student invitations start in S3.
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

    /// <summary>
    /// The class the Student says it is in (S4-D15; a canonical <c>academic.classes</c> id), or <c>null</c> when none
    /// is known. It is <b>descriptive only</b>: it never grants class access, never grants a subscription entitlement and
    /// is never read by class authorization (S4-D3R, constraint 6R). Approved class access is stored separately
    /// (<c>identity.student_class_access</c>, OB-1) and is granted only by an Admin.
    /// </summary>
    public Guid? DeclaredClassId { get; private set; }

    /// <summary>
    /// Records the declared class, or clears it with <c>null</c>. The database checks that the id is a canonical class.
    /// This changes nothing about the Student's access.
    /// </summary>
    public void DeclareClass(Guid? classId)
    {
        if (classId == Guid.Empty)
        {
            throw new ArgumentException("A declared class is a class id or none.", nameof(classId));
        }

        DeclaredClassId = classId;
    }

    /// <summary>
    /// The Student's optional primary/current class (OB-4), or <c>null</c>. It is always one of the Student's
    /// <b>currently approved</b> classes: the database enforces it with a composite foreign key to an approved
    /// <c>student_class_access</c> row of this Student. It never grants access or an entitlement by itself; it only
    /// selects among approved classes. Without a profile there is no primary class.
    /// </summary>
    public Guid? PrimaryClassId { get; private set; }

    /// <summary>Selects one of this Student's approved classes as the primary class.</summary>
    public void SetPrimaryClass(StudentClassAccess access)
    {
        ArgumentNullException.ThrowIfNull(access);
        access.RequireOwnProfile(this);
        if (!access.IsApproved)
        {
            throw new InvalidOperationException("Only an approved class can be the primary class.");
        }

        PrimaryClassId = access.ClassId;
    }

    /// <summary>Clears the primary class (also done by <see cref="StudentClassAccess.Revoke"/> for that class).</summary>
    public void ClearPrimaryClass() => PrimaryClassId = null;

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

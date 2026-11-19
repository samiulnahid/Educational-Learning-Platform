namespace LearningPlatform.Domain.Identity;

/// <summary>The state of a Student's approved class access (S4-D3R): approved now, or revoked.</summary>
public enum StudentClassAccessStatus
{
    Approved,
    Revoked,
}

/// <summary>
/// A Student's <b>approved</b> access to one class (SZ-04; S4-D3R, S4-D15, OB-1; <c>identity.student_class_access</c>).
/// Only an Admin grants or revokes it (SuperAdmin in S4, OB-2); the declared class never creates it. One row per Student
/// and class: a revocation keeps the row (status <see cref="StudentClassAccessStatus.Revoked"/>), and a later approval
/// reuses it, so no history row is ever deleted; the full history is in the audit log (written by the use case, S4.3).
/// The row references the Student <b>user</b>, not the profile, so a Student may hold approved access without a
/// <c>student_profiles</c> row. The database allows only Student accounts (a generated Student role id and a composite
/// foreign key to <c>users (id, role_id)</c>).
/// <para>Approved access is necessary, never sufficient, for premium content: the subscription entitlement is a
/// separate check (S4-D17). The scope rule (active, not deleted, verified email) belongs to the class-scope service
/// (S4-D16, S4.2).</para>
/// </summary>
public sealed class StudentClassAccess
{
    private StudentClassAccess()
    {
    }

    /// <summary>A new approval of <paramref name="classId"/> for the Student <paramref name="studentUserId"/>.</summary>
    public StudentClassAccess(Guid studentUserId, Guid classId, Guid approvedBy, DateTimeOffset approvedAt)
    {
        if (studentUserId == Guid.Empty)
        {
            throw new ArgumentException("Class access belongs to a Student.", nameof(studentUserId));
        }

        if (classId == Guid.Empty)
        {
            throw new ArgumentException("Class access needs a class.", nameof(classId));
        }

        RequireActor(approvedBy, nameof(approvedBy));
        StudentUserId = studentUserId;
        ClassId = classId;
        Status = StudentClassAccessStatus.Approved;
        ApprovedBy = approvedBy;
        ApprovedAt = approvedAt;
    }

    public Guid StudentUserId { get; private set; }

    /// <summary>A canonical <c>academic.classes</c> id.</summary>
    public Guid ClassId { get; private set; }

    public StudentClassAccessStatus Status { get; private set; }

    public bool IsApproved => Status == StudentClassAccessStatus.Approved;

    /// <summary>Who approved the current (or last) approval.</summary>
    public Guid ApprovedBy { get; private set; }

    public DateTimeOffset ApprovedAt { get; private set; }

    /// <summary>Who revoked it; set only while revoked.</summary>
    public Guid? RevokedBy { get; private set; }

    /// <summary>When it was revoked; set only while revoked.</summary>
    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>
    /// Revokes the access. If <paramref name="profile"/> (the Student's profile, when it exists) has this class as its
    /// primary class, the primary class is cleared as well, so the caller saves both changes in one transaction and a
    /// primary class never points to revoked access (OB-4; the database enforces it too).
    /// </summary>
    public void Revoke(Guid revokedBy, DateTimeOffset revokedAt, StudentProfile? profile)
    {
        if (!IsApproved)
        {
            throw new InvalidOperationException("Only approved class access can be revoked.");
        }

        RequireActor(revokedBy, nameof(revokedBy));
        if (revokedAt < ApprovedAt)
        {
            throw new ArgumentException("A revocation cannot precede the approval.", nameof(revokedAt));
        }

        if (profile is not null)
        {
            RequireOwnProfile(profile);
            if (profile.PrimaryClassId == ClassId)
            {
                profile.ClearPrimaryClass();
            }
        }

        Status = StudentClassAccessStatus.Revoked;
        RevokedBy = revokedBy;
        RevokedAt = revokedAt;
    }

    /// <summary>Approves revoked access again, reusing this row; the previous revocation stays in the audit log.</summary>
    public void Approve(Guid approvedBy, DateTimeOffset approvedAt)
    {
        if (IsApproved)
        {
            throw new InvalidOperationException("Class access is already approved.");
        }

        RequireActor(approvedBy, nameof(approvedBy));
        if (approvedAt < RevokedAt)
        {
            throw new ArgumentException("A new approval cannot precede the revocation.", nameof(approvedAt));
        }

        Status = StudentClassAccessStatus.Approved;
        ApprovedBy = approvedBy;
        ApprovedAt = approvedAt;
        RevokedBy = null;
        RevokedAt = null;
    }

    internal void RequireOwnProfile(StudentProfile profile)
    {
        if (profile.UserId != StudentUserId)
        {
            throw new ArgumentException("The profile belongs to another Student.", nameof(profile));
        }
    }

    private static void RequireActor(Guid actor, string parameter)
    {
        if (actor == Guid.Empty)
        {
            throw new ArgumentException("The change records who made it.", parameter);
        }
    }
}

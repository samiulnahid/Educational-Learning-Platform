namespace LearningPlatform.Domain.Identity;

/// <summary>
/// The four fixed system roles with their stable names and fixed ids (seeded by migration).
/// The ids never change, so code and data can refer to them safely.
/// </summary>
public static class SystemRoles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string AcademicAdmin = "AcademicAdmin";
    public const string Marketing = "Marketing";
    public const string Student = "Student";

    public static readonly Guid SuperAdminId = new("00000000-0000-7000-8000-000000000001");
    public static readonly Guid AcademicAdminId = new("00000000-0000-7000-8000-000000000002");
    public static readonly Guid MarketingId = new("00000000-0000-7000-8000-000000000003");
    public static readonly Guid StudentId = new("00000000-0000-7000-8000-000000000004");

    /// <summary>All system roles, in display order.</summary>
    public static IReadOnlyList<Role> All { get; } =
    [
        new(SuperAdminId, SuperAdmin, "Full platform access."),
        new(AcademicAdminId, AcademicAdmin, "Academic and content management for assigned classes."),
        new(MarketingId, Marketing, "Marketing features and assigned students (Layer 1 or 2 in the marketing profile)."),
        new(StudentId, Student, "Learning features for the student's class and subscription."),
    ];
}

using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Identity;

/// <summary>
/// <c>identity.student_profiles</c> (S1), with the nullable <c>declared_class_id</c> (S4.1, S4-D15): a foreign key to
/// the canonical <c>academic.classes</c> (no duplicate class entity, constraint 1), <c>RESTRICT</c> on delete (classes
/// are fixed reference data and are never deleted). The declared class is descriptive only and never an access source;
/// approved access lives in <c>identity.student_class_access</c> (OB-1). The referring marketer follows in S3.
/// </summary>
internal sealed class StudentProfileConfiguration : IEntityTypeConfiguration<StudentProfile>
{
    /// <summary>Database-only column: always <c>'Approved'</c> (GENERATED ALWAYS ... STORED), for the primary-class key.</summary>
    internal const string PrimaryClassAccessStatusColumn = "PrimaryClassAccessStatus";

    /// <summary>
    /// The primary-class foreign key (S4.1b, OB-4): (<c>user_id</c>, <c>primary_class_id</c>,
    /// <c>primary_class_access_status</c>) → <c>student_class_access (student_user_id, class_id, status)</c>, so the
    /// primary class is always an <b>approved</b> class of <b>this</b> Student. It is <c>DEFERRABLE INITIALLY
    /// DEFERRED</c> (checked at commit), so revoking the primary class and clearing it can be saved in one transaction in
    /// either order, and a revocation without clearing fails at commit. Created by SQL in migration M4b (not in the EF
    /// model: EF cannot express a deferrable key, and the target's status must stay changeable). A <c>NULL</c> primary
    /// class is not checked (<c>MATCH SIMPLE</c>).
    /// </summary>
    internal const string PrimaryClassForeignKey = "fk_student_profiles_student_class_access_primary_class";

    public void Configure(EntityTypeBuilder<StudentProfile> builder)
    {
        builder.ToTable("student_profiles", "identity");

        builder.HasKey(profile => profile.UserId);
        builder.Property(profile => profile.UserId).ValueGeneratedNever();

        builder.HasOne<ApplicationUser>()
            .WithOne()
            .HasForeignKey<StudentProfile>(profile => profile.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(profile => profile.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Class>()
            .WithMany()
            .HasForeignKey(profile => profile.DeclaredClassId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_student_profiles_classes_declared_class_id");

        // S4.1b (OB-4): the optional primary class and its generated constant for the deferred composite key above.
        builder.Property<string>(PrimaryClassAccessStatusColumn)
            .HasMaxLength(StudentClassAccessConfiguration.StatusMaxLength)
            .HasComputedColumnSql($"'{nameof(StudentClassAccessStatus.Approved)}'", stored: true);
    }
}

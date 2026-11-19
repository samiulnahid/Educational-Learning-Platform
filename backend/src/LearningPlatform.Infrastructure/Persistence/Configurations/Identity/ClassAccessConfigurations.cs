using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Identity;

/// <summary>
/// <c>identity.user_class_access</c> (S4.1b; S4-D5, S4-D7): the classes of AcademicAdmin and Marketing accounts. The
/// database enforces the eligible roles twice: <c>ck_user_class_access_role_id</c> allows only AcademicAdmin and
/// Marketing, and the composite foreign key (<c>user_id</c>, <c>role_id</c>) → <c>users (id, role_id)</c> requires the
/// stated role to be the account's actual role. Classes are the canonical <c>academic.classes</c>. Every foreign key
/// restricts deletes (accounts are soft-deleted, classes are fixed). Seeded empty (default deny, S4-D4).
/// </summary>
internal sealed class UserClassAccessConfiguration : IEntityTypeConfiguration<UserClassAccess>
{
    public void Configure(EntityTypeBuilder<UserClassAccess> builder)
    {
        builder.ToTable("user_class_access", "identity", table => table.HasCheckConstraint(
            "ck_user_class_access_role_id",
            $"role_id IN ('{SystemRoles.AcademicAdminId}', '{SystemRoles.MarketingId}')"));

        builder.HasKey(access => new { access.UserId, access.ClassId }).HasName("pk_user_class_access");

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(access => new { access.UserId, access.RoleId })
            .HasPrincipalKey(user => new { user.Id, user.RoleId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_user_class_access_users_user_id_role_id");

        builder.HasOne<Class>()
            .WithMany()
            .HasForeignKey(access => access.ClassId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_user_class_access_classes_class_id");

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(access => access.GrantedBy)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_user_class_access_users_granted_by");

        builder.HasIndex(access => access.ClassId).HasDatabaseName("ix_user_class_access_class_id");
    }
}

/// <summary>
/// <c>identity.student_class_access</c> (S4.1b; S4-D3R, S4-D15, OB-1): a Student's approved class access, one row per
/// Student and class (primary key), never deleted on revocation (status). The database enforces:
/// <list type="bullet">
/// <item>Students only: <c>role_id</c> is a generated constant (the Student role) and the composite foreign key
/// (<c>student_user_id</c>, <c>role_id</c>) → <c>users (id, role_id)</c> refuses any other account;</item>
/// <item>the status values, and revocation data present exactly while revoked (and not before the approval);</item>
/// <item>canonical classes; restricted deletes everywhere.</item>
/// </list>
/// The unique index (<c>student_user_id</c>, <c>class_id</c>, <c>status</c>) is the target of the primary-class foreign
/// key of <c>student_profiles</c> (<see cref="StudentProfileConfiguration"/>), which is created in migration M4b by SQL
/// because it is <c>DEFERRABLE INITIALLY DEFERRED</c> (EF cannot model that) and because modelling it in EF would make
/// <c>status</c> part of a key and so unchangeable.
/// </summary>
internal sealed class StudentClassAccessConfiguration : IEntityTypeConfiguration<StudentClassAccess>
{
    /// <summary>Database-only column: always the Student role id (GENERATED ALWAYS ... STORED).</summary>
    internal const string RoleIdColumn = "RoleId";

    public void Configure(EntityTypeBuilder<StudentClassAccess> builder)
    {
        var approved = nameof(StudentClassAccessStatus.Approved);
        var revoked = nameof(StudentClassAccessStatus.Revoked);
        builder.ToTable("student_class_access", "identity", table =>
        {
            table.HasCheckConstraint("ck_student_class_access_status", $"status IN ('{approved}', '{revoked}')");
            table.HasCheckConstraint(
                "ck_student_class_access_revocation",
                $"(status = '{approved}' AND revoked_by IS NULL AND revoked_at IS NULL) OR " +
                $"(status = '{revoked}' AND revoked_by IS NOT NULL AND revoked_at IS NOT NULL AND revoked_at >= approved_at)");
        });

        builder.HasKey(access => new { access.StudentUserId, access.ClassId }).HasName("pk_student_class_access");
        builder.Property(access => access.Status).HasConversion<string>().HasMaxLength(StatusMaxLength);
        builder.Ignore(access => access.IsApproved);

        builder.Property<Guid>(RoleIdColumn).HasComputedColumnSql($"'{SystemRoles.StudentId}'::uuid", stored: true);

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(nameof(StudentClassAccess.StudentUserId), RoleIdColumn)
            .HasPrincipalKey(user => new { user.Id, user.RoleId })
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_student_class_access_users_student_user_id_role_id");

        builder.HasOne<Class>()
            .WithMany()
            .HasForeignKey(access => access.ClassId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_student_class_access_classes_class_id");

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(access => access.ApprovedBy)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_student_class_access_users_approved_by");

        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(access => access.RevokedBy)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_student_class_access_users_revoked_by");

        builder.HasIndex(access => access.ClassId).HasDatabaseName("ix_student_class_access_class_id");
        builder.HasIndex(access => new { access.StudentUserId, access.ClassId, access.Status })
            .IsUnique()
            .HasDatabaseName(PrimaryClassTargetIndex);
    }

    internal const int StatusMaxLength = 20;

    /// <summary>The unique index the primary-class foreign key references (created in M4b).</summary>
    internal const string PrimaryClassTargetIndex = "ux_student_class_access_student_user_id_class_id_status";
}

using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Academic;

/// <summary>
/// <c>academic.classes</c>: the eight fixed classes 5–12 (reference data with fixed ids, like the roles). No status:
/// a class without published subjects is simply empty. S4 references these rows.
/// </summary>
internal sealed class ClassConfiguration : IEntityTypeConfiguration<Class>
{
    public void Configure(EntityTypeBuilder<Class> builder)
    {
        builder.ToTable("classes", AcademicMapping.Schema, table =>
            table.HasCheckConstraint("ck_classes_grade", $"grade BETWEEN {Class.MinGrade} AND {Class.MaxGrade}"));

        builder.HasKey(schoolClass => schoolClass.Id);
        builder.Property(schoolClass => schoolClass.Id).ValueGeneratedNever();
        builder.Ignore(schoolClass => schoolClass.SupportsGroups);
        builder.HasIndex(schoolClass => schoolClass.Grade).IsUnique().HasDatabaseName("ux_classes_grade");

        builder.HasData(AcademicReferenceData.Classes.Select(schoolClass => new { schoolClass.Id, schoolClass.Grade }));
    }
}

/// <summary>
/// <c>academic.curriculum_editions</c> (L1-B §3, §4; decision B1): written only by reviewed migrations. The single
/// seeded edition is the provisional <c>NCTB-BN-INITIAL</c>; the database allows only the NCTB board and the Bangla
/// Version stream, and a non-provisional edition must carry its official title.
/// </summary>
internal sealed class CurriculumEditionConfiguration : IEntityTypeConfiguration<CurriculumEdition>
{
    public void Configure(EntityTypeBuilder<CurriculumEdition> builder)
    {
        builder.ToTable("curriculum_editions", AcademicMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_curriculum_editions_code", $"code ~ '{CurriculumEdition.CodePattern}'");
            table.HasCheckConstraint("ck_curriculum_editions_board", $"board IN ('{CurriculumEdition.BoardNctb}')");
            table.HasCheckConstraint("ck_curriculum_editions_stream", "stream IN ('BanglaVersion')");
            table.HasCheckConstraint("ck_curriculum_editions_status", "status IN ('Active', 'Retired')");
            table.HasCheckConstraint(
                "ck_curriculum_editions_official_year",
                $"official_year IS NULL OR official_year BETWEEN {CurriculumEdition.MinOfficialYear} AND {CurriculumEdition.MaxOfficialYear}");
            table.HasCheckConstraint("ck_curriculum_editions_verified", "is_provisional OR official_title IS NOT NULL");
        });

        builder.HasKey(edition => edition.Id);
        builder.Property(edition => edition.Id).ValueGeneratedNever();
        builder.Property(edition => edition.Code).HasMaxLength(CurriculumEdition.CodeMaxLength);
        builder.Property(edition => edition.Label).HasMaxLength(CurriculumEdition.LabelMaxLength);
        builder.Property(edition => edition.Board).HasMaxLength(CurriculumEdition.BoardMaxLength);
        builder.Property(edition => edition.Stream).HasConversion<string>().HasMaxLength(CurriculumEdition.StreamMaxLength);
        builder.Property(edition => edition.PrimaryLanguageCode).HasMaxLength(Language.CodeMaxLength);
        builder.Property(edition => edition.Status).HasConversion<string>().HasMaxLength(CurriculumEdition.StatusMaxLength);
        builder.Property(edition => edition.OfficialTitle).HasMaxLength(CurriculumEdition.OfficialTitleMaxLength);
        builder.Ignore(edition => edition.IsActive);
        builder.HasIndex(edition => edition.Code).IsUnique().HasDatabaseName("ux_curriculum_editions_code");

        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(edition => edition.PrimaryLanguageCode)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_curriculum_editions_languages_primary_language_code");

        var edition = AcademicReferenceData.InitialEdition;
        builder.HasData(new
        {
            edition.Id,
            edition.Code,
            edition.Label,
            edition.Board,
            edition.Stream,
            edition.PrimaryLanguageCode,
            edition.Status,
            edition.IsProvisional,
            edition.OfficialTitle,
            edition.OfficialYear,
            CreatedAt = AcademicReferenceData.SeededAt,
            CreatedBy = (Guid?)null,
            UpdatedAt = (DateTimeOffset?)null,
            UpdatedBy = (Guid?)null,
        });
    }
}

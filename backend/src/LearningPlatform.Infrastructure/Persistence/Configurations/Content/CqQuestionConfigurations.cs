using LearningPlatform.Domain.Content;
using LearningPlatform.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Content;

// L6.2 CQ authoring: the CQ part of a CqQuestion version, in the content schema. Row rules are CHECK constraints here;
// the cross-table rules (rows change only while their version is a Draft, only for CqQuestion items, a version is
// submitted only with a complete CQ, a text belongs to a part of the same version) are created by the migration in SQL.
// Writes go through CqQuestionRepository (explicit SQL), never change tracking.

internal sealed class CqPartConfiguration : IEntityTypeConfiguration<CqPart>
{
    public void Configure(EntityTypeBuilder<CqPart> builder)
    {
        builder.ToTable("cq_parts", ContentMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_cq_parts_position", $"position BETWEEN 1 AND {CqRules.MaxParts}");
            table.HasCheckConstraint("ck_cq_parts_marks", $"marks BETWEEN {CqRules.MinMarks} AND {CqRules.MaxMarks}");
        });

        builder.HasKey(part => part.Id).HasName("pk_cq_parts");
        builder.Property(part => part.Id).ValueGeneratedNever();
        // The target of the texts' composite foreign keys (a text belongs to a part of the same version).
        builder.HasAlternateKey(part => new { part.Id, part.VersionId }).HasName("ux_cq_parts_id_version_id");
        builder.HasOne<ContentVersion>().WithMany().HasForeignKey(part => part.VersionId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_cq_parts_versions_version_id");
        builder.HasIndex(part => new { part.VersionId, part.Position }).IsUnique().HasDatabaseName("ux_cq_parts_version_id_position");
    }
}

internal sealed class CqPartPromptConfiguration : IEntityTypeConfiguration<CqPartPrompt>
{
    public void Configure(EntityTypeBuilder<CqPartPrompt> builder)
    {
        builder.ToTable("cq_part_prompts", ContentMapping.Schema, table =>
            table.HasCheckConstraint("ck_cq_part_prompts_text", $"text ~ '[^[:space:]]' AND char_length(text) <= {CqRules.PromptMaxLength}"));

        builder.HasKey(text => new { text.PartId, text.LanguageCode }).HasName("pk_cq_part_prompts");
        builder.Property(text => text.LanguageCode).HasMaxLength(TextNoteText.LanguageCodeMaxLength);
        builder.HasOne<CqPart>().WithMany().HasForeignKey(text => new { text.PartId, text.VersionId })
            .HasPrincipalKey(part => new { part.Id, part.VersionId })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_cq_part_prompts_parts");
        builder.HasOne<Language>().WithMany().HasForeignKey(text => text.LanguageCode)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_cq_part_prompts_languages_language_code");
        builder.HasIndex(text => text.VersionId).HasDatabaseName("ix_cq_part_prompts_version_id");
        builder.HasIndex(text => text.LanguageCode).HasDatabaseName("ix_cq_part_prompts_language_code");
    }
}

internal sealed class CqPartAnswerConfiguration : IEntityTypeConfiguration<CqPartAnswer>
{
    public void Configure(EntityTypeBuilder<CqPartAnswer> builder)
    {
        builder.ToTable("cq_part_answers", ContentMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_cq_part_answers_present", "model_answer IS NOT NULL OR marking_guide IS NOT NULL");
            table.HasCheckConstraint("ck_cq_part_answers_model_answer",
                $"model_answer IS NULL OR (model_answer ~ '[^[:space:]]' AND char_length(model_answer) <= {CqRules.ModelAnswerMaxLength})");
            table.HasCheckConstraint("ck_cq_part_answers_marking_guide",
                $"marking_guide IS NULL OR (marking_guide ~ '[^[:space:]]' AND char_length(marking_guide) <= {CqRules.MarkingGuideMaxLength})");
        });

        builder.HasKey(text => new { text.PartId, text.LanguageCode }).HasName("pk_cq_part_answers");
        builder.Property(text => text.LanguageCode).HasMaxLength(TextNoteText.LanguageCodeMaxLength);
        builder.HasOne<CqPart>().WithMany().HasForeignKey(text => new { text.PartId, text.VersionId })
            .HasPrincipalKey(part => new { part.Id, part.VersionId })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_cq_part_answers_parts");
        builder.HasOne<Language>().WithMany().HasForeignKey(text => text.LanguageCode)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_cq_part_answers_languages_language_code");
        builder.HasIndex(text => text.VersionId).HasDatabaseName("ix_cq_part_answers_version_id");
        builder.HasIndex(text => text.LanguageCode).HasDatabaseName("ix_cq_part_answers_language_code");
    }
}

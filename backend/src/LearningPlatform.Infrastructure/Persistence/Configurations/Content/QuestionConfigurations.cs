using LearningPlatform.Domain.Content;
using LearningPlatform.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Content;

// L4 question bank: the question part of an McqQuestion version, in the content schema. Row rules are CHECK constraints
// here; the cross-table rules (rows change only while their version is a Draft, only for McqQuestion items, a version
// is submitted only with a complete question, an option text belongs to an option of the same version) are created by
// the migration in SQL. Writes go through QuestionRepository (explicit SQL), never change tracking.

internal sealed class QuestionDetailConfiguration : IEntityTypeConfiguration<QuestionDetail>
{
    public void Configure(EntityTypeBuilder<QuestionDetail> builder)
    {
        builder.ToTable("question_details", ContentMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_question_details_difficulty", $"difficulty IN ({ContentMapping.In<QuestionDifficulty>()})");
            table.HasCheckConstraint("ck_question_details_tags", $"cardinality(tags) <= {QuestionRules.MaxTags} AND array_position(tags, NULL) IS NULL");
        });

        builder.HasKey(detail => detail.VersionId).HasName("pk_question_details");
        builder.Property(detail => detail.Difficulty).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        builder.Property(detail => detail.Tags).HasColumnType("text[]");
        builder.HasOne<ContentVersion>().WithOne().HasForeignKey<QuestionDetail>(detail => detail.VersionId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_question_details_versions_version_id");
        builder.HasIndex(detail => detail.Tags).HasMethod("gin").HasDatabaseName("ix_question_details_tags");
    }
}

internal sealed class QuestionOptionConfiguration : IEntityTypeConfiguration<QuestionOption>
{
    public void Configure(EntityTypeBuilder<QuestionOption> builder)
    {
        builder.ToTable("question_options", ContentMapping.Schema, table =>
            table.HasCheckConstraint("ck_question_options_position", $"position BETWEEN 1 AND {QuestionRules.MaxOptions}"));

        builder.HasKey(option => option.Id).HasName("pk_question_options");
        builder.Property(option => option.Id).ValueGeneratedNever();
        // The target of the option texts' composite foreign key (a text belongs to an option of the same version).
        builder.HasAlternateKey(option => new { option.Id, option.VersionId }).HasName("ux_question_options_id_version_id");
        builder.HasOne<ContentVersion>().WithMany().HasForeignKey(option => option.VersionId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_question_options_versions_version_id");
        builder.HasIndex(option => new { option.VersionId, option.Position }).IsUnique().HasDatabaseName("ux_question_options_version_id_position");
    }
}

internal sealed class QuestionOptionTranslationConfiguration : IEntityTypeConfiguration<QuestionOptionTranslation>
{
    public void Configure(EntityTypeBuilder<QuestionOptionTranslation> builder)
    {
        builder.ToTable("question_option_translations", ContentMapping.Schema, table =>
            table.HasCheckConstraint("ck_question_option_translations_text", $"text ~ '[^[:space:]]' AND char_length(text) <= {QuestionRules.OptionTextMaxLength}"));

        builder.HasKey(text => new { text.OptionId, text.LanguageCode }).HasName("pk_question_option_translations");
        builder.Property(text => text.LanguageCode).HasMaxLength(TextNoteText.LanguageCodeMaxLength);
        builder.HasOne<QuestionOption>().WithMany().HasForeignKey(text => new { text.OptionId, text.VersionId })
            .HasPrincipalKey(option => new { option.Id, option.VersionId })
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_question_option_translations_options");
        builder.HasOne<Language>().WithMany().HasForeignKey(text => text.LanguageCode)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_question_option_translations_languages_language_code");
        builder.HasIndex(text => text.VersionId).HasDatabaseName("ix_question_option_translations_version_id");
        builder.HasIndex(text => text.LanguageCode).HasDatabaseName("ix_question_option_translations_language_code");
    }
}

internal sealed class QuestionExplanationConfiguration : IEntityTypeConfiguration<QuestionExplanation>
{
    public void Configure(EntityTypeBuilder<QuestionExplanation> builder)
    {
        builder.ToTable("question_explanations", ContentMapping.Schema, table =>
            table.HasCheckConstraint("ck_question_explanations_text", $"text ~ '[^[:space:]]' AND char_length(text) <= {QuestionRules.ExplanationMaxLength}"));

        builder.HasKey(text => new { text.VersionId, text.LanguageCode }).HasName("pk_question_explanations");
        builder.Property(text => text.LanguageCode).HasMaxLength(TextNoteText.LanguageCodeMaxLength);
        builder.HasOne<ContentVersion>().WithMany().HasForeignKey(text => text.VersionId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_question_explanations_versions_version_id");
        builder.HasOne<Language>().WithMany().HasForeignKey(text => text.LanguageCode)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_question_explanations_languages_language_code");
        builder.HasIndex(text => text.LanguageCode).HasDatabaseName("ix_question_explanations_language_code");
    }
}

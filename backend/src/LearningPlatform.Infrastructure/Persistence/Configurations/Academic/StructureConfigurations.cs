using LearningPlatform.Domain.Academic;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Academic;

/// <summary>
/// <c>academic.subjects</c> (L1-B §3): one edition and one class (both restrict), a code unique per edition and class
/// among non-deleted subjects, and sibling order per (class, edition). Order is not a unique index: reorders run under
/// a parent lock (L1-B §6).
/// </summary>
internal sealed class SubjectConfiguration : IEntityTypeConfiguration<Subject>
{
    public void Configure(EntityTypeBuilder<Subject> builder)
    {
        builder.ToTable("subjects", AcademicMapping.Schema, table =>
        {
            AcademicMapping.NodeChecks(table, "subjects");
            table.HasCheckConstraint("ck_subjects_code", $"code ~ '{Subject.CodePattern}'");
        });
        AcademicMapping.NodeColumns(builder);
        builder.Property(subject => subject.Code).HasMaxLength(Subject.CodeMaxLength);

        builder.HasOne<CurriculumEdition>()
            .WithMany()
            .HasForeignKey(subject => subject.EditionId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_subjects_curriculum_editions_edition_id");
        builder.HasOne<Class>()
            .WithMany()
            .HasForeignKey(subject => subject.ClassId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_subjects_classes_class_id");

        builder.HasIndex(subject => new { subject.EditionId, subject.ClassId, subject.Code })
            .IsUnique()
            .HasFilter(AcademicMapping.NotDeleted)
            .HasDatabaseName("ux_subjects_edition_id_class_id_code");
        builder.HasIndex(subject => new { subject.ClassId, subject.EditionId, subject.DisplayOrder })
            .HasFilter(AcademicMapping.NotDeleted)
            .HasDatabaseName("ix_subjects_class_id_edition_id_display_order");

        builder.HasMany(subject => subject.Groups)
            .WithOne()
            .HasForeignKey(group => group.SubjectId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_subject_groups_subjects_subject_id");
        builder.Navigation(subject => subject.Groups).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasMany(subject => subject.Translations)
            .WithOne()
            .HasForeignKey(translation => translation.SubjectId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_subject_translations_subjects_subject_id");
        builder.Navigation(subject => subject.Translations).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

/// <summary>
/// <c>academic.subject_groups</c> (decision B2): no row means the subject is common to every group of its class.
/// That groups exist only for Classes 9–12 is a domain rule (<see cref="Subject.SetGroups"/>), not a database trigger.
/// </summary>
internal sealed class SubjectGroupAssignmentConfiguration : IEntityTypeConfiguration<SubjectGroupAssignment>
{
    public void Configure(EntityTypeBuilder<SubjectGroupAssignment> builder)
    {
        builder.ToTable("subject_groups", AcademicMapping.Schema, table =>
            table.HasCheckConstraint("ck_subject_groups_group_code", "group_code IN ('Science', 'BusinessStudies', 'Humanities')"));

        builder.HasKey(group => new { group.SubjectId, group.GroupCode }).HasName("pk_subject_groups");
        builder.Property(group => group.GroupCode).HasConversion<string>().HasMaxLength(SubjectGroupAssignment.GroupCodeMaxLength);
    }
}

internal sealed class ChapterConfiguration : IEntityTypeConfiguration<Chapter>
{
    public void Configure(EntityTypeBuilder<Chapter> builder)
    {
        builder.ToTable("chapters", AcademicMapping.Schema, table => AcademicMapping.NodeChecks(table, "chapters"));
        AcademicMapping.NodeColumns(builder);

        builder.HasOne<Subject>()
            .WithMany()
            .HasForeignKey(chapter => chapter.SubjectId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_chapters_subjects_subject_id");
        builder.HasIndex(chapter => new { chapter.SubjectId, chapter.DisplayOrder })
            .HasFilter(AcademicMapping.NotDeleted)
            .HasDatabaseName("ix_chapters_subject_id_display_order");

        builder.HasMany(chapter => chapter.Translations)
            .WithOne()
            .HasForeignKey(translation => translation.ChapterId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_chapter_translations_chapters_chapter_id");
        builder.Navigation(chapter => chapter.Translations).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class TopicConfiguration : IEntityTypeConfiguration<Topic>
{
    public void Configure(EntityTypeBuilder<Topic> builder)
    {
        builder.ToTable("topics", AcademicMapping.Schema, table => AcademicMapping.NodeChecks(table, "topics"));
        AcademicMapping.NodeColumns(builder);

        builder.HasOne<Chapter>()
            .WithMany()
            .HasForeignKey(topic => topic.ChapterId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_topics_chapters_chapter_id");
        builder.HasIndex(topic => new { topic.ChapterId, topic.DisplayOrder })
            .HasFilter(AcademicMapping.NotDeleted)
            .HasDatabaseName("ix_topics_chapter_id_display_order");

        builder.HasMany(topic => topic.Translations)
            .WithOne()
            .HasForeignKey(translation => translation.TopicId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_topic_translations_topics_topic_id");
        builder.Navigation(topic => topic.Translations).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class SubtopicConfiguration : IEntityTypeConfiguration<Subtopic>
{
    public void Configure(EntityTypeBuilder<Subtopic> builder)
    {
        builder.ToTable("subtopics", AcademicMapping.Schema, table => AcademicMapping.NodeChecks(table, "subtopics"));
        AcademicMapping.NodeColumns(builder);

        builder.HasOne<Topic>()
            .WithMany()
            .HasForeignKey(subtopic => subtopic.TopicId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_subtopics_topics_topic_id");
        builder.HasIndex(subtopic => new { subtopic.TopicId, subtopic.DisplayOrder })
            .HasFilter(AcademicMapping.NotDeleted)
            .HasDatabaseName("ix_subtopics_topic_id_display_order");

        builder.HasMany(subtopic => subtopic.Translations)
            .WithOne()
            .HasForeignKey(translation => translation.SubtopicId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("fk_subtopic_translations_subtopics_subtopic_id");
        builder.Navigation(subtopic => subtopic.Translations).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class SubjectTranslationConfiguration : IEntityTypeConfiguration<SubjectTranslation>
{
    public void Configure(EntityTypeBuilder<SubjectTranslation> builder) =>
        AcademicMapping.Translation(builder, "subject_translations", translation => new { translation.SubjectId, translation.LanguageCode });
}

internal sealed class ChapterTranslationConfiguration : IEntityTypeConfiguration<ChapterTranslation>
{
    public void Configure(EntityTypeBuilder<ChapterTranslation> builder) =>
        AcademicMapping.Translation(builder, "chapter_translations", translation => new { translation.ChapterId, translation.LanguageCode });
}

internal sealed class TopicTranslationConfiguration : IEntityTypeConfiguration<TopicTranslation>
{
    public void Configure(EntityTypeBuilder<TopicTranslation> builder) =>
        AcademicMapping.Translation(builder, "topic_translations", translation => new { translation.TopicId, translation.LanguageCode });
}

internal sealed class SubtopicTranslationConfiguration : IEntityTypeConfiguration<SubtopicTranslation>
{
    public void Configure(EntityTypeBuilder<SubtopicTranslation> builder) =>
        AcademicMapping.Translation(builder, "subtopic_translations", translation => new { translation.SubtopicId, translation.LanguageCode });
}

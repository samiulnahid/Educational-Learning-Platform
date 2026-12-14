using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Content;
using LearningPlatform.Domain.Platform;
using LearningPlatform.Infrastructure.Identity;
using LearningPlatform.Infrastructure.Persistence.Configurations.Content;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Assessment;

/// <summary>
/// The <c>assessment</c> schema (L5): quizzes with their texts and rules, Student attempts and the questions of each
/// attempt. Row rules are CHECK constraints here; the cross-row rules (a quiz's class is its anchor's class, texts and
/// rules change only while the quiz is a Draft, whitelisted status changes, an attempt question pins a Published
/// McqQuestion version of the same class, answers are written once and only while the attempt is InProgress, a
/// Submitted attempt is final, nothing is deleted) are created by the migration in SQL. Writes are explicit SQL.
/// </summary>
internal static class AssessmentMapping
{
    public const string Schema = "assessment";
}

internal sealed class QuizConfiguration : IEntityTypeConfiguration<Quiz>
{
    public void Configure(EntityTypeBuilder<Quiz> builder)
    {
        builder.ToTable("quizzes", AssessmentMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_quizzes_anchor_kind", $"anchor_kind IN ({ContentMapping.In<ContentAnchorKind>()})");
            table.HasCheckConstraint("ck_quizzes_status", $"status IN ({ContentMapping.In<QuizStatus>()})");
            table.HasCheckConstraint("ck_quizzes_anchor_columns",
                "(anchor_kind = 'Class' AND subject_id IS NULL AND chapter_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL)"
                + " OR (anchor_kind = 'Subject' AND subject_id IS NOT NULL AND chapter_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL)"
                + " OR (anchor_kind = 'Chapter' AND chapter_id IS NOT NULL AND subject_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL)"
                + " OR (anchor_kind = 'Topic' AND topic_id IS NOT NULL AND subject_id IS NULL AND chapter_id IS NULL AND subtopic_id IS NULL)"
                + " OR (anchor_kind = 'Subtopic' AND subtopic_id IS NOT NULL AND subject_id IS NULL AND chapter_id IS NULL AND topic_id IS NULL)");
            // published_by is the current approval: set exactly while the quiz is Published (cleared by unpublish and
            // archive), so every publication records a newly assigned reviewer; the history is in the audit log.
            table.HasCheckConstraint("ck_quizzes_status_fields",
                "(status = 'Draft' AND archived_at IS NULL AND published_by IS NULL)"
                + " OR (status = 'Published' AND published_at IS NOT NULL AND published_by IS NOT NULL AND archived_at IS NULL)"
                + " OR (status = 'Archived' AND archived_at IS NOT NULL AND published_by IS NULL)");
            // Reviewer ≠ author (I-11), as ck_version_decisions_actor_not_author for content: the publisher of a quiz is
            // never the administrator who created it, whatever the role.
            table.HasCheckConstraint("ck_quizzes_publisher_not_author", "published_by IS NULL OR published_by <> created_by");
        });

        builder.HasKey(quiz => quiz.Id).HasName("pk_quizzes");
        builder.Property(quiz => quiz.Id).ValueGeneratedNever();
        builder.Ignore(quiz => quiz.AnchorId);
        builder.Property(quiz => quiz.AnchorKind).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        builder.Property(quiz => quiz.Status).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        builder.Property(quiz => quiz.IsPreview).HasDefaultValue(false);
        ContentMapping.Xmin(builder.Property(quiz => quiz.Version));

        builder.HasOne<Class>().WithMany().HasForeignKey(quiz => quiz.ClassId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quizzes_classes_class_id");
        builder.HasOne<Subject>().WithMany().HasForeignKey(quiz => quiz.SubjectId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quizzes_subjects_subject_id");
        builder.HasOne<Chapter>().WithMany().HasForeignKey(quiz => quiz.ChapterId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quizzes_chapters_chapter_id");
        builder.HasOne<Topic>().WithMany().HasForeignKey(quiz => quiz.TopicId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quizzes_topics_topic_id");
        builder.HasOne<Subtopic>().WithMany().HasForeignKey(quiz => quiz.SubtopicId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quizzes_subtopics_subtopic_id");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(quiz => quiz.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quizzes_users_created_by");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(quiz => quiz.PublishedBy)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quizzes_users_published_by");

        builder.HasIndex(quiz => quiz.ClassId).HasDatabaseName("ix_quizzes_class_id");
        builder.HasIndex(quiz => quiz.SubjectId).HasDatabaseName("ix_quizzes_subject_id");
        builder.HasIndex(quiz => quiz.ChapterId).HasDatabaseName("ix_quizzes_chapter_id");
        builder.HasIndex(quiz => quiz.TopicId).HasDatabaseName("ix_quizzes_topic_id");
        builder.HasIndex(quiz => quiz.SubtopicId).HasDatabaseName("ix_quizzes_subtopic_id");
        builder.HasIndex(quiz => quiz.CreatedBy).HasDatabaseName("ix_quizzes_created_by");
        builder.HasIndex(quiz => quiz.PublishedBy).HasDatabaseName("ix_quizzes_published_by");
    }
}

internal sealed class QuizTranslationConfiguration : IEntityTypeConfiguration<QuizTranslation>
{
    public void Configure(EntityTypeBuilder<QuizTranslation> builder)
    {
        builder.ToTable("quiz_translations", AssessmentMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_quiz_translations_title", $"title ~ '[^[:space:]]' AND char_length(title) <= {QuizRules.TitleMaxLength}");
            table.HasCheckConstraint("ck_quiz_translations_description",
                $"description IS NULL OR (description ~ '[^[:space:]]' AND char_length(description) <= {QuizRules.DescriptionMaxLength})");
        });

        builder.HasKey(text => new { text.QuizId, text.LanguageCode }).HasName("pk_quiz_translations");
        builder.Property(text => text.LanguageCode).HasMaxLength(TextNoteText.LanguageCodeMaxLength);
        builder.Property(text => text.Title).HasMaxLength(QuizRules.TitleMaxLength);
        builder.HasOne<Quiz>().WithMany().HasForeignKey(text => text.QuizId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quiz_translations_quizzes_quiz_id");
        builder.HasOne<Language>().WithMany().HasForeignKey(text => text.LanguageCode)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quiz_translations_languages_language_code");
        builder.HasIndex(text => text.LanguageCode).HasDatabaseName("ix_quiz_translations_language_code");
    }
}

internal sealed class QuizRuleConfiguration : IEntityTypeConfiguration<QuizRule>
{
    public void Configure(EntityTypeBuilder<QuizRule> builder)
    {
        builder.ToTable("quiz_rules", AssessmentMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_quiz_rules_position", $"position BETWEEN 1 AND {QuizRules.MaxRules}");
            table.HasCheckConstraint("ck_quiz_rules_question_count", $"question_count BETWEEN 1 AND {QuizRules.MaxQuestionsPerRule}");
            table.HasCheckConstraint("ck_quiz_rules_difficulty", $"difficulty IS NULL OR difficulty IN ({ContentMapping.In<QuestionDifficulty>()})");
        });

        builder.HasKey(rule => new { rule.QuizId, rule.Position }).HasName("pk_quiz_rules");
        builder.Property(rule => rule.Difficulty).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        builder.HasOne<Quiz>().WithMany().HasForeignKey(rule => rule.QuizId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quiz_rules_quizzes_quiz_id");
    }
}

internal sealed class QuizAttemptConfiguration : IEntityTypeConfiguration<QuizAttempt>
{
    public void Configure(EntityTypeBuilder<QuizAttempt> builder)
    {
        builder.ToTable("quiz_attempts", AssessmentMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_quiz_attempts_status", $"status IN ({ContentMapping.In<QuizAttemptStatus>()})");
            table.HasCheckConstraint("ck_quiz_attempts_question_count", $"question_count BETWEEN 1 AND {QuizRules.MaxQuestions}");
            table.HasCheckConstraint("ck_quiz_attempts_status_fields",
                "(status = 'InProgress' AND correct_count IS NULL AND submitted_at IS NULL)"
                + " OR (status = 'Submitted' AND correct_count BETWEEN 0 AND question_count AND submitted_at IS NOT NULL)");
        });

        builder.HasKey(attempt => attempt.Id).HasName("pk_quiz_attempts");
        builder.Property(attempt => attempt.Id).ValueGeneratedNever();
        builder.Property(attempt => attempt.Status).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        builder.HasOne<Quiz>().WithMany().HasForeignKey(attempt => attempt.QuizId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quiz_attempts_quizzes_quiz_id");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(attempt => attempt.StudentId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quiz_attempts_users_student_id");
        builder.HasOne<Class>().WithMany().HasForeignKey(attempt => attempt.ClassId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_quiz_attempts_classes_class_id");

        // One InProgress attempt per Student and quiz (a concurrent start loses with ON CONFLICT DO NOTHING).
        builder.HasIndex(attempt => new { attempt.QuizId, attempt.StudentId }, "ux_quiz_attempts_quiz_id_student_id_in_progress")
            .IsUnique().HasFilter("status = 'InProgress'").HasDatabaseName("ux_quiz_attempts_quiz_id_student_id_in_progress");
        builder.HasIndex(attempt => new { attempt.StudentId, attempt.QuizId, attempt.SubmittedAt }, "ix_quiz_attempts_student_id_quiz_id_submitted_at")
            .HasDatabaseName("ix_quiz_attempts_student_id_quiz_id_submitted_at");
        builder.HasIndex(attempt => attempt.ClassId).HasDatabaseName("ix_quiz_attempts_class_id");
    }
}

internal sealed class QuizAttemptQuestionConfiguration : IEntityTypeConfiguration<QuizAttemptQuestion>
{
    public void Configure(EntityTypeBuilder<QuizAttemptQuestion> builder)
    {
        builder.ToTable("attempt_questions", AssessmentMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_attempt_questions_position", $"position BETWEEN 1 AND {QuizRules.MaxQuestions}");
            // Written as PostgreSQL deparses it (no BETWEEN before AND), so a dump restores the identical definition and the
            // backup verifier's constraint manifest matches.
            table.HasCheckConstraint("ck_attempt_questions_option_order",
                $"cardinality(option_order) >= {QuestionRules.MinOptions} AND cardinality(option_order) <= {QuestionRules.MaxOptions}"
                + " AND array_position(option_order, NULL::uuid) IS NULL");
            table.HasCheckConstraint("ck_attempt_questions_answer",
                "(selected_option_ids IS NULL AND is_correct IS NULL)"
                + " OR (selected_option_ids IS NOT NULL AND is_correct IS NOT NULL AND selected_option_ids <@ option_order"
                + $" AND cardinality(selected_option_ids) <= {QuestionRules.MaxOptions})");
        });

        builder.HasKey(question => new { question.AttemptId, question.Position }).HasName("pk_attempt_questions");
        builder.Property(question => question.OptionOrder).HasColumnType("uuid[]");
        builder.Property(question => question.SelectedOptionIds).HasColumnType("uuid[]");
        builder.HasOne<QuizAttempt>().WithMany().HasForeignKey(question => question.AttemptId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_attempt_questions_quiz_attempts_attempt_id");
        builder.HasOne<ContentItem>().WithMany().HasForeignKey(question => question.ItemId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_attempt_questions_items_item_id");
        builder.HasOne<ContentVersion>().WithMany().HasForeignKey(question => question.VersionId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_attempt_questions_versions_version_id");

        // A question appears at most once in an attempt.
        builder.HasIndex(question => new { question.AttemptId, question.ItemId }).IsUnique().HasDatabaseName("ux_attempt_questions_attempt_id_item_id");
        builder.HasIndex(question => question.ItemId).HasDatabaseName("ix_attempt_questions_item_id");
        builder.HasIndex(question => question.VersionId).HasDatabaseName("ix_attempt_questions_version_id");
    }
}

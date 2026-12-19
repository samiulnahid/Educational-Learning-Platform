using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Content;
using LearningPlatform.Domain.Platform;
using LearningPlatform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Content;

/// <summary>
/// The <c>content</c> schema (C0): items, versions, TextNote translations and the append-only review decisions. The
/// row-level rules are CHECK constraints here; every cross-row and cross-table rule (composite keys such as
/// reviewer ≠ author, the write-once decision references, the deferrable published-version pointer, the state machine,
/// immutability and the commit-time consistency of items and versions) is created by the migration in SQL, because
/// EF Core cannot express it. Writes never go through EF change tracking (ContentItemRepository runs ordered SQL).
/// </summary>
internal static class ContentMapping
{
    public const string Schema = "content";
    public const int EnumMaxLength = 30;

    /// <summary>PostgreSQL's system column <c>xmin</c>, the optimistic concurrency token.</summary>
    public static void Xmin(PropertyBuilder<uint> property) =>
        property.HasColumnName("xmin").HasColumnType("xid").IsRowVersion();

    public static string In<TEnum>() where TEnum : struct, Enum =>
        string.Join(", ", Enum.GetNames<TEnum>().Select(name => $"'{name}'"));
}

internal sealed class ContentItemConfiguration : IEntityTypeConfiguration<ContentItem>
{
    public void Configure(EntityTypeBuilder<ContentItem> builder)
    {
        builder.ToTable("items", ContentMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_items_anchor_kind", $"anchor_kind IN ({ContentMapping.In<ContentAnchorKind>()})");
            table.HasCheckConstraint("ck_items_content_type", $"content_type IN ({ContentMapping.In<ContentType>()})");
            table.HasCheckConstraint("ck_items_status", $"status IN ({ContentMapping.In<ContentItemStatus>()})");
            // Exactly the anchor column of the kind is set (a Class anchor is the class itself).
            table.HasCheckConstraint("ck_items_anchor_columns",
                "(anchor_kind = 'Class' AND subject_id IS NULL AND chapter_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL)"
                + " OR (anchor_kind = 'Subject' AND subject_id IS NOT NULL AND chapter_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL)"
                + " OR (anchor_kind = 'Chapter' AND chapter_id IS NOT NULL AND subject_id IS NULL AND topic_id IS NULL AND subtopic_id IS NULL)"
                + " OR (anchor_kind = 'Topic' AND topic_id IS NOT NULL AND subject_id IS NULL AND chapter_id IS NULL AND subtopic_id IS NULL)"
                + " OR (anchor_kind = 'Subtopic' AND subtopic_id IS NOT NULL AND subject_id IS NULL AND chapter_id IS NULL AND topic_id IS NULL)");
            table.HasCheckConstraint("ck_items_published_state", "published_state = 'Published'");
            // L3.1, owner decision D2: a video belongs to a Topic or a Subtopic only.
            table.HasCheckConstraint("ck_items_video_anchor", "content_type <> 'Video' OR anchor_kind IN ('Topic', 'Subtopic')");
            table.HasCheckConstraint("ck_items_archived",
                "(status = 'Active' AND archived_at IS NULL AND archived_by IS NULL)"
                + " OR (status = 'Archived' AND archived_at IS NOT NULL AND archived_by IS NOT NULL AND published_version_id IS NULL)");
        });

        builder.HasKey(item => item.Id).HasName("pk_items");
        builder.Property(item => item.Id).ValueGeneratedNever();
        builder.Ignore(item => item.AnchorId);
        builder.Property(item => item.AnchorKind).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        builder.Property(item => item.ContentType).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        builder.Property(item => item.Status).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        // The fixed value of the published-version pointer's state column (deferrable composite FK, migration).
        builder.Property<string>("PublishedState").HasColumnName("published_state").HasMaxLength(ContentMapping.EnumMaxLength)
            .HasDefaultValue(nameof(ContentVersionState.Published)).IsRequired();
        ContentMapping.Xmin(builder.Property(item => item.Version));
        // C.2: the free-preview designation; new items are not previews (their insert does not name the column).
        builder.Property(item => item.IsPreview).HasDefaultValue(false);
        // L2.1: the position within the anchor; the insert trigger sets it (after the anchor's last item), so inserts
        // never name it, and only a reorder changes it (Content_LessonStructure).
        builder.Property(item => item.SortOrder).HasColumnName("sort_order");

        builder.HasOne<Class>().WithMany().HasForeignKey(item => item.ClassId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_items_classes_class_id");
        builder.HasOne<Subject>().WithMany().HasForeignKey(item => item.SubjectId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_items_subjects_subject_id");
        builder.HasOne<Chapter>().WithMany().HasForeignKey(item => item.ChapterId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_items_chapters_chapter_id");
        builder.HasOne<Topic>().WithMany().HasForeignKey(item => item.TopicId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_items_topics_topic_id");
        builder.HasOne<Subtopic>().WithMany().HasForeignKey(item => item.SubtopicId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_items_subtopics_subtopic_id");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_items_users_created_by");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(item => item.ArchivedBy)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_items_users_archived_by");

        builder.HasIndex(item => item.ClassId).HasDatabaseName("ix_items_class_id");
        builder.HasIndex(item => item.SubjectId).HasDatabaseName("ix_items_subject_id");
        builder.HasIndex(item => item.ChapterId).HasDatabaseName("ix_items_chapter_id");
        builder.HasIndex(item => item.TopicId).HasDatabaseName("ix_items_topic_id");
        builder.HasIndex(item => item.SubtopicId).HasDatabaseName("ix_items_subtopic_id");
        builder.HasIndex(item => item.PublishedVersionId).HasDatabaseName("ix_items_published_version_id");
    }
}

internal sealed class ContentVersionConfiguration : IEntityTypeConfiguration<ContentVersion>
{
    public void Configure(EntityTypeBuilder<ContentVersion> builder)
    {
        builder.ToTable("versions", ContentMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_versions_number", "number >= 1");
            table.HasCheckConstraint("ck_versions_state", $"state IN ({ContentMapping.In<ContentVersionState>()})");
            table.HasCheckConstraint("ck_versions_withdrawal_category",
                $"withdrawal_reason_category IS NULL OR withdrawal_reason_category IN ({ContentMapping.In<WithdrawalReasonCategory>()})");
            table.HasCheckConstraint("ck_versions_decision_kinds",
                "approval_kind = 'Approved' AND revision_kind = 'RevisionRequested' AND restore_kind = 'Restored'");
            // G2: the review references and lifecycle fields each state requires or forbids (same row only; that the
            // referenced decision belongs to this version and has the right kind is the composite FKs' job).
            table.HasCheckConstraint("ck_versions_state_fields",
                "(state = 'Draft' AND submitted_at IS NULL AND required_language_code IS NULL AND approval_decision_id IS NULL"
                + " AND revision_decision_id IS NULL AND restore_decision_id IS NULL AND retracted_at IS NULL AND published_at IS NULL"
                + " AND superseded_at IS NULL AND withdrawn_at IS NULL AND archived_at IS NULL)"
                + " OR (state = 'Submitted' AND submitted_at IS NOT NULL AND required_language_code IS NOT NULL"
                + " AND approval_decision_id IS NULL AND revision_decision_id IS NULL AND retracted_at IS NULL AND published_at IS NULL"
                + " AND withdrawn_at IS NULL AND archived_at IS NULL)"
                + " OR (state = 'Retracted' AND submitted_at IS NOT NULL AND retracted_at IS NOT NULL AND approval_decision_id IS NULL"
                + " AND revision_decision_id IS NULL AND published_at IS NULL AND withdrawn_at IS NULL AND archived_at IS NULL)"
                + " OR (state = 'RevisionRequested' AND submitted_at IS NOT NULL AND revision_decision_id IS NOT NULL"
                + " AND approval_decision_id IS NULL AND published_at IS NULL AND withdrawn_at IS NULL AND archived_at IS NULL)"
                + " OR (state = 'Published' AND submitted_at IS NOT NULL AND approval_decision_id IS NOT NULL AND revision_decision_id IS NULL"
                + " AND published_at IS NOT NULL AND withdrawn_at IS NULL AND archived_at IS NULL)"
                + " OR (state = 'Superseded' AND approval_decision_id IS NOT NULL AND revision_decision_id IS NULL AND published_at IS NOT NULL"
                + " AND superseded_at IS NOT NULL AND withdrawn_at IS NULL AND archived_at IS NULL)"
                + " OR (state = 'Withdrawn' AND approval_decision_id IS NOT NULL AND revision_decision_id IS NULL AND published_at IS NOT NULL"
                + " AND withdrawn_at IS NOT NULL AND withdrawn_by IS NOT NULL AND withdrawal_reason_category IS NOT NULL"
                + " AND withdrawal_reason IS NOT NULL AND archived_at IS NULL)"
                + " OR (state = 'Archived' AND archived_at IS NOT NULL AND archived_by IS NOT NULL AND approval_decision_id IS NULL"
                + " AND revision_decision_id IS NULL AND published_at IS NULL AND withdrawn_at IS NULL"
                + " AND (submitted_at IS NULL OR retracted_at IS NOT NULL))");
            // L2.1: a lesson kind from the fixed list (that only TextNote versions have one, and always, is the
            // insert trigger's rule: it needs the item's content type).
            table.HasCheckConstraint("ck_versions_kind", $"kind IS NULL OR kind IN ({ContentMapping.In<TextNoteKind>()})");
            table.HasCheckConstraint("ck_versions_withdrawal_reason",
                "withdrawal_reason IS NULL OR (withdrawal_reason ~ '[^[:space:]]' AND char_length(withdrawal_reason) <= 2000)");
        });

        builder.HasKey(version => version.Id).HasName("pk_versions");
        builder.Property(version => version.Id).ValueGeneratedNever();
        builder.Property(version => version.State).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        builder.Property(version => version.WithdrawalReasonCategory).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        builder.Property(version => version.WithdrawalReason).HasMaxLength(TextNoteText.DecisionTextMaxLength);
        builder.Property(version => version.RequiredLanguageCode).HasMaxLength(TextNoteText.LanguageCodeMaxLength);
        builder.Property(version => version.Kind).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        // The fixed kinds of the write-once decision references (composite FKs to version_decisions, migration).
        builder.Property<string>("ApprovalKind").HasColumnName("approval_kind").HasMaxLength(ContentMapping.EnumMaxLength)
            .HasDefaultValue(nameof(ContentDecisionKind.Approved)).IsRequired();
        builder.Property<string>("RevisionKind").HasColumnName("revision_kind").HasMaxLength(ContentMapping.EnumMaxLength)
            .HasDefaultValue(nameof(ContentDecisionKind.RevisionRequested)).IsRequired();
        builder.Property<string>("RestoreKind").HasColumnName("restore_kind").HasMaxLength(ContentMapping.EnumMaxLength)
            .HasDefaultValue(nameof(ContentDecisionKind.Restored)).IsRequired();
        ContentMapping.Xmin(builder.Property(version => version.Version));

        builder.HasOne<ContentItem>().WithMany().HasForeignKey(version => version.ItemId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_versions_items_item_id");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(version => version.AuthorId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_versions_users_author_id");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(version => version.WithdrawnBy)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_versions_users_withdrawn_by");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(version => version.ArchivedBy)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_versions_users_archived_by");
        builder.HasOne<Language>().WithMany().HasForeignKey(version => version.RequiredLanguageCode)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_versions_languages_required_language_code");

        builder.HasIndex(version => new { version.ItemId, version.Number }).IsUnique().HasDatabaseName("ux_versions_item_id_number");
        // At most one Published version per item, and at most one open working version (Draft or Submitted). Named
        // indexes: two unnamed indexes on the same column would be merged into one by EF Core.
        builder.HasIndex(version => version.ItemId, "ux_versions_item_id_published").IsUnique().HasFilter("state = 'Published'").HasDatabaseName("ux_versions_item_id_published");
        builder.HasIndex(version => version.ItemId, "ux_versions_item_id_open").IsUnique().HasFilter("state IN ('Draft', 'Submitted')").HasDatabaseName("ux_versions_item_id_open");
        builder.HasIndex(version => version.AuthorId).HasDatabaseName("ix_versions_author_id");
    }
}

internal sealed class TextNoteTranslationConfiguration : IEntityTypeConfiguration<TextNoteTranslation>
{
    public void Configure(EntityTypeBuilder<TextNoteTranslation> builder)
    {
        builder.ToTable("text_note_translations", ContentMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_text_note_translations_title", "title ~ '[^[:space:]]'");
            table.HasCheckConstraint("ck_text_note_translations_body", $"body ~ '[^[:space:]]' AND char_length(body) <= {TextNoteText.BodyMaxLength}");
        });

        builder.HasKey(translation => new { translation.VersionId, translation.LanguageCode }).HasName("pk_text_note_translations");
        builder.Property(translation => translation.LanguageCode).HasMaxLength(TextNoteText.LanguageCodeMaxLength);
        builder.Property(translation => translation.Title).HasMaxLength(TextNoteText.TitleMaxLength);
        builder.HasOne<ContentVersion>().WithMany().HasForeignKey(translation => translation.VersionId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_text_note_translations_versions_version_id");
        builder.HasOne<Language>().WithMany().HasForeignKey(translation => translation.LanguageCode)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_text_note_translations_languages_language_code");
        builder.HasIndex(translation => translation.LanguageCode).HasDatabaseName("ix_text_note_translations_language_code");
    }
}

internal sealed class ContentVersionDecisionConfiguration : IEntityTypeConfiguration<ContentVersionDecision>
{
    public void Configure(EntityTypeBuilder<ContentVersionDecision> builder)
    {
        builder.ToTable("version_decisions", ContentMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_version_decisions_kind", $"kind IN ({ContentMapping.In<ContentDecisionKind>()})");
            // I-11: the actor of a decision is never the version's author (author_id is copied by a composite FK).
            table.HasCheckConstraint("ck_version_decisions_actor_not_author", "actor_id <> author_id");
            table.HasCheckConstraint("ck_version_decisions_text",
                "(kind = 'Approved' AND text IS NULL)"
                + " OR (kind IN ('RevisionRequested', 'Restored') AND text IS NOT NULL AND text ~ '[^[:space:]]' AND char_length(text) <= 2000)");
        });

        builder.HasKey(decision => decision.Id).HasName("pk_version_decisions");
        builder.Property(decision => decision.Id).ValueGeneratedNever();
        builder.Property(decision => decision.Kind).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        builder.Property(decision => decision.Text).HasMaxLength(TextNoteText.DecisionTextMaxLength);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(decision => decision.ActorId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_version_decisions_users_actor_id");
        // At most one review outcome per version (Approved or RevisionRequested); several Restored rows are allowed.
        builder.HasIndex(decision => decision.VersionId).IsUnique()
            .HasFilter("kind IN ('Approved', 'RevisionRequested')").HasDatabaseName("ux_version_decisions_version_id_outcome");
        builder.HasIndex(decision => decision.ActorId).HasDatabaseName("ix_version_decisions_actor_id");
    }
}

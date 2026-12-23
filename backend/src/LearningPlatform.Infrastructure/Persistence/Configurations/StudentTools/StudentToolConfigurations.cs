using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Content;
using LearningPlatform.Domain.StudentTools;
using LearningPlatform.Infrastructure.Identity;
using LearningPlatform.Infrastructure.Persistence.Configurations.Content;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.StudentTools;

/// <summary>
/// L9a Student tools (schema <c>student_tools</c>): bookmarks and lesson notes. A bookmark's target is an exclusive arc of
/// three real foreign keys (lesson, quiz, test), exactly one set and matching its kind, never a polymorphic id. Writes are
/// explicit SQL; the cross-table rules (a Student account, the target's class, a lesson item, the per-Student limits, the
/// note's version step) are database triggers (<c>StudentToolsSql</c>).
/// </summary>
internal static class StudentToolMapping
{
    public const string Schema = "student_tools";
}

internal sealed class BookmarkConfiguration : IEntityTypeConfiguration<Bookmark>
{
    public void Configure(EntityTypeBuilder<Bookmark> builder)
    {
        builder.ToTable("bookmarks", StudentToolMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_bookmarks_target_kind", $"target_kind IN ({ContentMapping.In<BookmarkTargetKind>()})");
            table.HasCheckConstraint("ck_bookmarks_target",
                "(target_kind = 'Lesson' AND content_item_id IS NOT NULL AND quiz_id IS NULL AND test_id IS NULL)"
                + " OR (target_kind = 'Quiz' AND quiz_id IS NOT NULL AND content_item_id IS NULL AND test_id IS NULL)"
                + " OR (target_kind = 'Test' AND test_id IS NOT NULL AND content_item_id IS NULL AND quiz_id IS NULL)");
        });

        builder.HasKey(bookmark => bookmark.Id).HasName("pk_bookmarks");
        builder.Property(bookmark => bookmark.Id).ValueGeneratedNever();
        builder.Property(bookmark => bookmark.TargetKind).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(bookmark => bookmark.StudentId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_bookmarks_users_student_id");
        builder.HasOne<ContentItem>().WithMany().HasForeignKey(bookmark => bookmark.ContentItemId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_bookmarks_items_content_item_id");
        builder.HasOne<Quiz>().WithMany().HasForeignKey(bookmark => bookmark.QuizId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_bookmarks_quizzes_quiz_id");
        builder.HasOne<Test>().WithMany().HasForeignKey(bookmark => bookmark.TestId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_bookmarks_tests_test_id");
        builder.HasOne<Class>().WithMany().HasForeignKey(bookmark => bookmark.ClassId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_bookmarks_classes_class_id");

        // One bookmark per Student and target (an add that finds one changes nothing: ON CONFLICT DO NOTHING).
        builder.HasIndex(bookmark => new { bookmark.StudentId, bookmark.ContentItemId }).IsUnique()
            .HasFilter("content_item_id IS NOT NULL").HasDatabaseName("ux_bookmarks_student_id_content_item_id");
        builder.HasIndex(bookmark => new { bookmark.StudentId, bookmark.QuizId }).IsUnique()
            .HasFilter("quiz_id IS NOT NULL").HasDatabaseName("ux_bookmarks_student_id_quiz_id");
        builder.HasIndex(bookmark => new { bookmark.StudentId, bookmark.TestId }).IsUnique()
            .HasFilter("test_id IS NOT NULL").HasDatabaseName("ux_bookmarks_student_id_test_id");
        builder.HasIndex(bookmark => new { bookmark.StudentId, bookmark.ClassId, bookmark.CreatedAt }).HasDatabaseName("ix_bookmarks_student_id_class_id_created_at");
        builder.HasIndex(bookmark => bookmark.ContentItemId).HasDatabaseName("ix_bookmarks_content_item_id");
        builder.HasIndex(bookmark => bookmark.QuizId).HasDatabaseName("ix_bookmarks_quiz_id");
        builder.HasIndex(bookmark => bookmark.TestId).HasDatabaseName("ix_bookmarks_test_id");
        builder.HasIndex(bookmark => bookmark.ClassId).HasDatabaseName("ix_bookmarks_class_id");
    }
}

internal sealed class StudentNoteConfiguration : IEntityTypeConfiguration<StudentNote>
{
    public void Configure(EntityTypeBuilder<StudentNote> builder)
    {
        builder.ToTable("notes", StudentToolMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_notes_body", $"body ~ '[^[:space:]]' AND char_length(body) <= {StudentToolRules.NoteMaxLength}");
            table.HasCheckConstraint("ck_notes_version", "version >= 1");
            table.HasCheckConstraint("ck_notes_updated_at", "updated_at >= created_at");
        });

        builder.HasKey(note => note.Id).HasName("pk_notes");
        builder.Property(note => note.Id).ValueGeneratedNever();
        builder.Property(note => note.Body).HasColumnType("text");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(note => note.StudentId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_notes_users_student_id");
        builder.HasOne<ContentItem>().WithMany().HasForeignKey(note => note.ContentItemId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_notes_items_content_item_id");
        builder.HasOne<Class>().WithMany().HasForeignKey(note => note.ClassId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_notes_classes_class_id");

        // One note per Student and lesson.
        builder.HasIndex(note => new { note.StudentId, note.ContentItemId }).IsUnique().HasDatabaseName("ux_notes_student_id_content_item_id");
        builder.HasIndex(note => new { note.StudentId, note.ClassId, note.UpdatedAt }).HasDatabaseName("ix_notes_student_id_class_id_updated_at");
        builder.HasIndex(note => note.ContentItemId).HasDatabaseName("ix_notes_content_item_id");
        builder.HasIndex(note => note.ClassId).HasDatabaseName("ix_notes_class_id");
    }
}

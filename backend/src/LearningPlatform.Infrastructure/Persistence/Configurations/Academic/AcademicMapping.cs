using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Academic;

/// <summary>
/// Shared mapping of the academic schema (L1-B §3): the node columns and checks of <c>subjects</c>, <c>chapters</c>,
/// <c>topics</c> and <c>subtopics</c>, and the four translation tables.
/// </summary>
internal static class AcademicMapping
{
    public const string Schema = "academic";

    /// <summary>The partial-index predicate of non-deleted rows.</summary>
    public const string NotDeleted = "is_deleted = false";

    /// <summary>The node checks of one table (named <c>ck_&lt;table&gt;_…</c>).</summary>
    public static void NodeChecks(TableBuilder table, string tableName)
    {
        table.HasCheckConstraint($"ck_{tableName}_display_order", "display_order >= 1");
        table.HasCheckConstraint($"ck_{tableName}_status", "status IN ('Draft', 'Published', 'Archived')");
        table.HasCheckConstraint(
            $"ck_{tableName}_published",
            "status <> 'Published' OR (published_at IS NOT NULL AND first_published_at IS NOT NULL)");
        table.HasCheckConstraint(
            $"ck_{tableName}_deleted_state",
            "(is_deleted = false AND deleted_at IS NULL AND deleted_by IS NULL) OR (is_deleted = true AND deleted_at IS NOT NULL)");
        table.HasCheckConstraint(
            $"ck_{tableName}_deleted_never_published",
            "is_deleted = false OR (first_published_at IS NULL AND status <> 'Published')");
    }

    /// <summary>
    /// The node columns: status as text (database default <c>Draft</c>, the CLR default), soft delete (database
    /// default <c>false</c>) with a global query filter, and <c>xmin</c> as the concurrency token.
    /// </summary>
    public static void NodeColumns<TNode>(EntityTypeBuilder<TNode> builder)
        where TNode : AcademicNode
    {
        builder.HasKey(node => node.Id);
        builder.Property(node => node.Id).ValueGeneratedNever();
        builder.Ignore(node => node.Kind);
        builder.Property(node => node.Status)
            .HasConversion<string>()
            .HasMaxLength(AcademicNode.StatusMaxLength)
            .HasDefaultValue(NodeStatus.Draft);
        builder.Property(node => node.IsDeleted).HasDefaultValue(false);
        Version(builder.Property(node => node.Version));

        // Soft-deleted items are invisible to every query (database-design-principles §5).
        builder.HasQueryFilter(node => !node.IsDeleted);
    }

    /// <summary>
    /// One translation table: primary key (the item id, <c>language_code</c>), the language from
    /// <c>platform.languages</c> (restrict), a name with at least one non-whitespace character (the POSIX class
    /// <c>[:space:]</c>, so names of only spaces, tabs or line breaks are rejected; L1.1a) and <c>xmin</c> as the
    /// concurrency token. The relationship to the item is required and restricted (deleting the item is refused); a
    /// removed translation is deleted explicitly by the persistence caller (see <see cref="AcademicNode"/>).
    /// </summary>
    public static void Translation<TTranslation>(
        EntityTypeBuilder<TTranslation> builder,
        string tableName,
        System.Linq.Expressions.Expression<Func<TTranslation, object?>> key)
        where TTranslation : AcademicTranslation
    {
        builder.ToTable(tableName, Schema, table =>
            table.HasCheckConstraint($"ck_{tableName}_name", "name ~ '[^[:space:]]'"));

        builder.HasKey(key).HasName($"pk_{tableName}");
        builder.Property(translation => translation.LanguageCode).HasMaxLength(AcademicTranslation.LanguageCodeMaxLength);
        builder.Property(translation => translation.Name).HasMaxLength(AcademicTranslation.NameMaxLength);
        builder.Property(translation => translation.Description).HasMaxLength(AcademicTranslation.DescriptionMaxLength);
        Version(builder.Property(translation => translation.Version));

        builder.HasOne<Language>()
            .WithMany()
            .HasForeignKey(translation => translation.LanguageCode)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName($"fk_{tableName}_languages_language_code");
    }

    /// <summary>PostgreSQL's system column <c>xmin</c> (never created by migrations), named explicitly.</summary>
    private static void Version(PropertyBuilder<uint> property) =>
        property.HasColumnName("xmin").HasColumnType("xid").IsRowVersion();
}

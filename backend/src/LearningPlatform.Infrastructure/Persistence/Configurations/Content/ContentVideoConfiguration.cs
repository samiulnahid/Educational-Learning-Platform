using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Content;

/// <summary>
/// <c>content.videos</c> (L3.1): one provider video per reservation. The row rules are CHECK constraints here (known
/// status and failure code, positive limits, a provider id exactly from AwaitingUpload on, a failure code exactly when
/// Failed or Abandoned, a Ready video within its limits); the migration adds the transition trigger, the
/// one-pending-reservation index, the no-delete rule and <c>content.record_video_status</c>.
/// </summary>
internal sealed class ContentVideoConfiguration : IEntityTypeConfiguration<ContentVideo>
{
    public const int ProviderVideoIdMaxLength = 100;

    public void Configure(EntityTypeBuilder<ContentVideo> builder)
    {
        builder.ToTable("videos", ContentMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_videos_status", $"status IN ({ContentMapping.In<VideoStatus>()})");
            table.HasCheckConstraint("ck_videos_failure_code", $"failure_code IS NULL OR failure_code IN ({ContentMapping.In<VideoFailure>()})");
            table.HasCheckConstraint("ck_videos_limits", "max_bytes > 0 AND max_duration_seconds > 0");
            table.HasCheckConstraint("ck_videos_measures", "(size_bytes IS NULL OR size_bytes >= 0) AND (duration_seconds IS NULL OR duration_seconds >= 0)");
            table.HasCheckConstraint("ck_videos_provider_video_id",
                "(provider_video_id IS NULL OR provider_video_id ~ '^[A-Za-z0-9_-]{1,100}$') "
                + "AND (status <> 'Reserved' OR provider_video_id IS NULL) "
                + "AND (status NOT IN ('AwaitingUpload', 'Processing', 'Ready', 'Failed') OR provider_video_id IS NOT NULL)");
            table.HasCheckConstraint("ck_videos_failure",
                "(status IN ('Failed', 'Abandoned')) = (failure_code IS NOT NULL) AND (status = 'Abandoned') = (failure_code IS NOT DISTINCT FROM 'NotAttached')");
            table.HasCheckConstraint("ck_videos_ready",
                "(status = 'Ready') = (ready_at IS NOT NULL) AND (status <> 'Ready' OR (size_bytes IS NOT NULL AND size_bytes <= max_bytes "
                + "AND duration_seconds IS NOT NULL AND duration_seconds <= max_duration_seconds))");
        });

        builder.HasKey(video => video.Id).HasName("pk_videos");
        builder.Property(video => video.Id).ValueGeneratedNever();
        builder.Property(video => video.Status).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        builder.Property(video => video.FailureCode).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        builder.Property(video => video.ProviderVideoId).HasMaxLength(ProviderVideoIdMaxLength);

        builder.HasOne<ContentItem>().WithMany().HasForeignKey(video => video.ItemId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_videos_items_item_id");
        builder.HasOne<ContentVersion>().WithMany().HasForeignKey(video => video.VersionId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_videos_versions_version_id");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(video => video.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_videos_users_created_by");

        builder.HasIndex(video => video.ProviderVideoId).IsUnique().HasDatabaseName("ux_videos_provider_video_id");
        // At most one reservation per Draft may wait for the provider (a concurrent second request is refused).
        builder.HasIndex(video => video.VersionId).IsUnique().HasFilter("status = 'Reserved'").HasDatabaseName("ux_videos_version_id_reserved");
        builder.HasIndex(video => new { video.VersionId, video.CreatedAt }).HasDatabaseName("ix_videos_version_id_created_at");
        builder.HasIndex(video => video.ItemId).HasDatabaseName("ix_videos_item_id");
        builder.HasIndex(video => new { video.ClassId, video.Status }).HasDatabaseName("ix_videos_class_id_status");
        builder.HasIndex(video => video.CreatedBy).HasDatabaseName("ix_videos_created_by");
    }
}

/// <summary>
/// <c>content.version_videos</c> (L3.1): the video of a version (at most one). The migration adds the trigger that allows
/// changes only while the version is a Draft of a Video item, with a video of the same item that is not finished badly.
/// </summary>
internal sealed class ContentVersionVideoConfiguration : IEntityTypeConfiguration<ContentVersionVideo>
{
    public void Configure(EntityTypeBuilder<ContentVersionVideo> builder)
    {
        builder.ToTable("version_videos", ContentMapping.Schema);
        builder.HasKey(link => link.VersionId).HasName("pk_version_videos");
        builder.Property(link => link.VersionId).ValueGeneratedNever();

        builder.HasOne<ContentVersion>().WithMany().HasForeignKey(link => link.VersionId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_version_videos_versions_version_id");
        builder.HasOne<ContentVideo>().WithMany().HasForeignKey(link => link.VideoId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_version_videos_videos_video_id");
        builder.HasIndex(link => link.VideoId).HasDatabaseName("ix_version_videos_video_id");
    }
}

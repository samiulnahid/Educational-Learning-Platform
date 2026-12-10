using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Application.Content.Assets;
using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Content;

/// <summary>
/// <c>content.version_assets</c> (OB-61): the files of a version. The row rules are CHECK constraints here (accepted
/// kind, size within 1 byte–25 MB, a 32-byte digest, the generated storage-key format, a non-blank display name); the
/// migration adds the trigger that allows inserts and deletes only while the version is a Draft and no update at all.
/// </summary>
internal sealed class ContentAssetConfiguration : IEntityTypeConfiguration<ContentAsset>
{
    public void Configure(EntityTypeBuilder<ContentAsset> builder)
    {
        builder.ToTable("version_assets", ContentMapping.Schema, table =>
        {
            table.HasCheckConstraint("ck_version_assets_kind", $"kind IN ({ContentMapping.In<ContentAssetKind>()})");
            table.HasCheckConstraint("ck_version_assets_size_bytes", $"size_bytes BETWEEN 1 AND {ContentAssetFiles.MaxSizeBytes}");
            table.HasCheckConstraint("ck_version_assets_sha256", "octet_length(sha256) = 32");
            table.HasCheckConstraint("ck_version_assets_storage_key", $"storage_key ~ '^{StorageKeys.ContentAssets}/[0-9a-f]{{32}}$'");
            table.HasCheckConstraint("ck_version_assets_file_name", "file_name ~ '[^[:space:]]' AND file_name !~ '[/\\\\[:cntrl:]]'");
        });

        builder.HasKey(asset => asset.Id).HasName("pk_version_assets");
        builder.Property(asset => asset.Id).ValueGeneratedNever();
        builder.Property(asset => asset.Kind).HasConversion<string>().HasMaxLength(ContentMapping.EnumMaxLength);
        builder.Property(asset => asset.FileName).HasMaxLength(ContentAssetFiles.FileNameMaxLength);
        builder.Property(asset => asset.StorageKey).HasMaxLength(StorageKeys.ContentAssets.Length + 33);

        builder.HasOne<ContentVersion>().WithMany().HasForeignKey(asset => asset.VersionId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_version_assets_versions_version_id");
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(asset => asset.CreatedBy)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_version_assets_users_created_by");

        builder.HasIndex(asset => asset.StorageKey).IsUnique().HasDatabaseName("ux_version_assets_storage_key");
        builder.HasIndex(asset => new { asset.VersionId, asset.CreatedAt }).HasDatabaseName("ix_version_assets_version_id_created_at");
        builder.HasIndex(asset => asset.CreatedBy).HasDatabaseName("ix_version_assets_created_by");
    }
}

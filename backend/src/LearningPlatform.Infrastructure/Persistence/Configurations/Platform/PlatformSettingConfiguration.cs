using LearningPlatform.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Platform;

internal sealed class PlatformSettingConfiguration : IEntityTypeConfiguration<PlatformSetting>
{
    public void Configure(EntityTypeBuilder<PlatformSetting> builder)
    {
        builder.ToTable("settings", "platform");

        builder.HasKey(setting => setting.Key);
        builder.Property(setting => setting.Key).HasMaxLength(PlatformSetting.KeyMaxLength);
        builder.Property(setting => setting.Value).HasColumnType("jsonb");
    }
}

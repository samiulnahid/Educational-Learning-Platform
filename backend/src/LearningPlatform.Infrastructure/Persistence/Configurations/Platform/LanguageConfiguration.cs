using LearningPlatform.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Platform;

internal sealed class LanguageConfiguration : IEntityTypeConfiguration<Language>
{
    public void Configure(EntityTypeBuilder<Language> builder)
    {
        builder.ToTable("languages", "platform");

        builder.HasKey(language => language.Code);
        builder.Property(language => language.Code).HasMaxLength(Language.CodeMaxLength);
        builder.Property(language => language.EnglishName).HasMaxLength(Language.NameMaxLength);
        builder.Property(language => language.NativeName).HasMaxLength(Language.NameMaxLength);

        // Reference data (database-design-principles §9). The platform DEFAULT language is not
        // decided here; it lives in platform.settings.
        builder.HasData(
            new { Code = "bn", EnglishName = "Bangla", NativeName = "বাংলা", SortOrder = 1, IsEnabled = true },
            new { Code = "en", EnglishName = "English", NativeName = "English", SortOrder = 2, IsEnabled = true });
    }
}

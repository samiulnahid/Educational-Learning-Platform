using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Platform;

/// <summary>
/// <c>platform.data_protection_keys</c>: the shared ASP.NET Core Data Protection key ring of the
/// API and the Worker (decision D7). Each key's XML is encrypted with the X.509 certificate before
/// it is stored.
/// </summary>
internal sealed class DataProtectionKeyConfiguration : IEntityTypeConfiguration<DataProtectionKey>
{
    public void Configure(EntityTypeBuilder<DataProtectionKey> builder) =>
        builder.ToTable("data_protection_keys", "platform");
}

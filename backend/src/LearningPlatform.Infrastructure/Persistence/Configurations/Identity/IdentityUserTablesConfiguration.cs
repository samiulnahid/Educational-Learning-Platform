using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LearningPlatform.Infrastructure.Persistence.Configurations.Identity;

/// <summary>
/// Identity's user claims, logins and tokens, moved into the <c>identity</c> schema. Claims and
/// logins are unused initially; <c>user_tokens</c> will hold the TOTP authenticator key (SZ-08).
/// Identity's role tables are not mapped at all: <c>AppDbContext</c> derives from
/// <c>IdentityUserContext</c>, and roles are the platform's own table.
/// </summary>
internal sealed class IdentityUserClaimConfiguration : IEntityTypeConfiguration<IdentityUserClaim<Guid>>
{
    public void Configure(EntityTypeBuilder<IdentityUserClaim<Guid>> builder) =>
        builder.ToTable("user_claims", "identity");
}

internal sealed class IdentityUserLoginConfiguration : IEntityTypeConfiguration<IdentityUserLogin<Guid>>
{
    public void Configure(EntityTypeBuilder<IdentityUserLogin<Guid>> builder)
    {
        builder.ToTable("user_logins", "identity");
        IdentityColumnMapping.KeepUnboundedText(builder.Property(login => login.LoginProvider));
        IdentityColumnMapping.KeepUnboundedText(builder.Property(login => login.ProviderKey));
    }
}

internal sealed class IdentityUserTokenConfiguration : IEntityTypeConfiguration<IdentityUserToken<Guid>>
{
    public void Configure(EntityTypeBuilder<IdentityUserToken<Guid>> builder)
    {
        builder.ToTable("user_tokens", "identity");
        IdentityColumnMapping.KeepUnboundedText(builder.Property(token => token.LoginProvider));
        IdentityColumnMapping.KeepUnboundedText(builder.Property(token => token.Name));
    }
}

/// <summary>
/// Keeps the Identity schema independent of how Identity's services are registered. When
/// <c>IdentityOptions</c> are present in DI, Identity's schema version 2 mapping gives some string
/// columns a maximum length (phone number 256, login and token keys 128); without them it does not.
/// <c>Identity_Initial</c> was generated and applied with unbounded <c>text</c> for these columns, so
/// they are pinned to that, in both cases (approved S1.2 decision, option (a)).
/// </summary>
internal static class IdentityColumnMapping
{
    public static void KeepUnboundedText<TProperty>(PropertyBuilder<TProperty> property) =>
        property.Metadata.SetMaxLength(null);
}

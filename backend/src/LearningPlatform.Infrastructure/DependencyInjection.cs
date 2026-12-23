using LearningPlatform.Application.Academic;
using LearningPlatform.Infrastructure.Academic;
using LearningPlatform.Application.Identity.TwoFactor;
using LearningPlatform.Infrastructure.Identity.TwoFactor;
using LearningPlatform.Application.Audit.AuditLogs;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Infrastructure.Auditing;
using LearningPlatform.Infrastructure.Identity;
using LearningPlatform.Infrastructure.Identity.Sessions;
using LearningPlatform.Infrastructure.Identity.Users;
using LearningPlatform.Application.Identity.Users;
using LearningPlatform.Application.Identity.Roles;
using LearningPlatform.Infrastructure.Identity.Authorization;
using LearningPlatform.Application.Identity.Me.Sessions;
using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Application.Platform.CacheGenerations;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Infrastructure.Caching;
using LearningPlatform.Infrastructure.Email;
using LearningPlatform.Infrastructure.Identity.AccountTokens;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.Infrastructure.Persistence.Interceptors;
using LearningPlatform.Infrastructure.Platform.CacheGenerations;
using LearningPlatform.Infrastructure.Platform.DataProtection;
using LearningPlatform.Infrastructure.Platform.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace LearningPlatform.Infrastructure;

public static class DependencyInjection
{
    public const string PostgresConnectionStringName = "Postgres";
    public const string RedisConnectionStringName = "Redis";
    public const string ReadyHealthCheckTag = "ready";

    /// <summary>
    /// Registers persistence, the audit write path, Identity's core services, Redis, Data Protection
    /// and other infrastructure services. The host registers <see cref="ICurrentUser"/> and
    /// <see cref="IRequestContext"/>.
    /// Requires <c>ConnectionStrings:Postgres</c> and <c>ConnectionStrings:Redis</c>
    /// (env vars <c>ConnectionStrings__Postgres</c> / <c>ConnectionStrings__Redis</c> or user-secrets),
    /// the Data Protection certificate settings (<c>DataProtection:Certificate:*</c>) and <c>Frontend:BaseUrl</c>.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = GetRequiredConnectionString(configuration, PostgresConnectionStringName);
        var redisConnectionString = GetRequiredConnectionString(configuration, RedisConnectionStringName);

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<AuditableEntityInterceptor>();

        services.AddDbContext<AppDbContext>((serviceProvider, options) =>
        {
            options
                .UseNpgsql(connectionString, npgsql =>
                    npgsql.MigrationsHistoryTable("__ef_migrations_history", "public"))
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(serviceProvider.GetRequiredService<AuditableEntityInterceptor>());
        });

        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<ITransactionRunner, TransactionRunner>();
        services.AddScoped<IAuditLog, EfAuditLog>();

        services.AddIdentityCoreServices();
        services.AddScoped<IUserAccountService, UserAccountService>();
        services.AddScoped<IUserReadQueries, UserReadQueries>();
        services.AddScoped<ISessionStore, SessionStore>();
        services.AddScoped<ISessionReadQueries, SessionReadQueries>();
        services.AddScoped<ISessionValidator, SessionValidator>();
        services.AddScoped<IPasswordSignInService, PasswordSignInService>();
        services.AddScoped<ITwoFactorChallengeStore, TwoFactorChallengeStore>();
        services.AddScoped<ITwoFactorAccountService, TwoFactorAccountService>();
        services.AddScoped<ISessionRefreshService, SessionRefreshService>();
        services.AddScoped<IRolePermissionRepository, RolePermissionRepository>();
        services.AddScoped<IRoleReadQueries, RoleReadQueries>();
        services.AddScoped<IAuditLogReadQueries, AuditLogReadQueries>();
        services.AddScoped<IAuditCursorProtector, DataProtectionAuditCursorProtector>();

        // L1.2a: Academic structure persistence.
        services.AddScoped<IAcademicNodeRepository, AcademicNodeRepository>();
        services.AddScoped<IAcademicReadQueries, AcademicReadQueries>();

        // C0: content governance persistence, the academic anchors it uses, and its L1 deletion reference check.
        services.AddScoped<IAcademicAnchors, AcademicAnchors>();
        services.AddScoped<Application.Content.IContentItemRepository, Content.ContentItemRepository>();
        services.AddScoped<Application.Content.IContentReadQueries, Content.ContentReadQueries>();
        services.AddScoped<Application.Content.Questions.IQuestionRepository, Content.QuestionRepository>();
        services.AddScoped<Application.Content.Questions.IQuestionReadQueries, Content.QuestionReadQueries>();
        services.AddScoped<Application.Content.Questions.ICqQuestionRepository, Content.CqQuestionRepository>();
        services.AddScoped<Application.Content.Questions.ICqQuestionReadQueries, Content.CqQuestionReadQueries>();
        services.AddScoped<Application.Assessment.IQuizRepository, Assessment.QuizRepository>();
        services.AddScoped<Application.Assessment.IQuizReadQueries, Assessment.QuizReadQueries>();
        services.AddScoped<Application.Assessment.IQuizAttemptRepository, Assessment.QuizAttemptRepository>();
        services.AddScoped<Application.Assessment.IQuizAttemptReadQueries, Assessment.QuizAttemptReadQueries>();
        services.AddScoped<Application.Assessment.Progress.IStudentProgressReadQueries, Assessment.StudentProgressReadQueries>();
        services.AddScoped<Application.Assessment.Mistakes.IStudentMistakeReadQueries, Assessment.StudentMistakeReadQueries>();
        services.AddScoped<Application.Assessment.Mistakes.IRevisionAttemptRepository, Assessment.RevisionAttemptRepository>();
        services.AddScoped<Application.Assessment.Mistakes.IRevisionAttemptReadQueries, Assessment.RevisionAttemptReadQueries>();
        services.AddScoped<Application.StudentTools.IStudentToolTargetReads, StudentTools.StudentToolTargetReads>();
        services.AddScoped<Application.StudentTools.IBookmarkRepository, StudentTools.BookmarkRepository>();
        services.AddScoped<Application.StudentTools.IBookmarkReadQueries, StudentTools.BookmarkReadQueries>();
        services.AddScoped<Application.StudentTools.INoteRepository, StudentTools.NoteRepository>();
        services.AddScoped<Application.StudentTools.INoteReadQueries, StudentTools.NoteReadQueries>();
        services.AddScoped<Application.Assessment.ITestRepository, Assessment.TestRepository>();
        services.AddScoped<Application.Assessment.ITestReadQueries, Assessment.TestReadQueries>();
        services.AddScoped<Application.Assessment.ITestAttemptRepository, Assessment.TestAttemptRepository>();
        services.AddScoped<Application.Assessment.ITestAttemptReadQueries, Assessment.TestAttemptReadQueries>();
        services.AddScoped<Application.Assessment.ICqTestReads, Assessment.CqTestReads>();
        services.AddScoped<Application.Assessment.IGradingRepository, Assessment.GradingRepository>();
        services.AddScoped<Application.Assessment.IGradingReadQueries, Assessment.GradingReadQueries>();
        services.AddScoped<IAcademicReferenceCheck, Content.ContentAcademicReferenceCheck>();
        // C.2: no Subscription module yet (milestone D), so nobody holds an entitlement (fail closed).
        services.AddSingleton<Application.Subscription.ISubscriptionEntitlements, Subscription.NoSubscriptionEntitlements>();

        // OB-61: content assets and their private file storage (section FileStorage; unconfigured means unavailable).
        services.AddScoped<Application.Content.Assets.IContentAssetRepository, Content.ContentAssetRepository>();
        // OB-61 object tracking: database functions only (the API reserves, quarantines and completes releases; the
        // Worker's hourly cleanup claims and deletes).
        services.AddScoped<Application.Content.Assets.Objects.IContentAssetObjects, Content.ContentAssetObjects>();
        services.AddScoped<Application.Content.Assets.Objects.IAssetObjectCleanupStore, Content.AssetObjectCleanupStore>();
        Storage.FileStorageOptions.Register(services, configuration);

        // L3.1: video lessons; the provider and the upload limits (section Video; unconfigured means unavailable).
        services.AddScoped<Application.Content.Videos.IContentVideoRepository, Content.ContentVideoRepository>();
        Video.VideoOptions.Register(services, configuration);
        // L3.2a B2: the Worker's video status checks (database functions only; only the Worker's job uses them).
        services.AddScoped<Application.Content.Videos.StatusSync.IVideoStatusSyncStore, Content.VideoStatusSyncStore>();

        // G1 Email Outbox, S1: outbox persistence and the purpose-bound token payload protection (no flow uses it yet).
        // The recipient row lock is Identity's (module boundary): Notification never queries identity.users itself.
        services.AddScoped<Application.Identity.Accounts.IAccountRowLock, Identity.Users.AccountRowLock>();
        // The account-token format is Identity's too (stateless): Notification checks tokens through it.
        services.AddSingleton<Application.Identity.AccountTokens.IAccountTokenFormat, Identity.AccountTokens.AccountTokenFormat>();
        services.AddScoped<Application.Notification.IOutboxMessageRepository, Notification.OutboxMessageRepository>();
        services.AddScoped<Application.Notification.IAccountTokenPayloadProtector, Notification.DataProtectionAccountTokenPayloadProtector>();
        // G1 S2: the dispatcher's fenced outbox statements, and Identity's read-only "is this token email still
        // deliverable, and to whom" check (Notification never reads identity tables itself).
        services.AddScoped<Application.Notification.IOutboxDispatchRepository, Notification.OutboxDispatchRepository>();
        services.AddScoped<Application.Identity.AccountTokens.IAccountTokenDispatchCheck, Identity.AccountTokens.AccountTokenDispatchCheck>();
        // G1 S3: the dispatcher's settings (only the retry delays are configurable, within G1-4; validated at startup),
        // the retry jitter and the in-process metrics (no exporter: OB-55).
        Notification.NotificationDispatchOptions.Register(services, configuration);
        services.AddSingleton<Application.Notification.Dispatch.IOutboxRetryJitter, Notification.SharedRandomRetryJitter>();
        services.AddMetrics();
        services.AddSingleton<Application.Notification.Dispatch.IOutboxDispatchMetrics, Notification.OutboxDispatchMetrics>();

        // C.1a: the visible academic tree (Student browsing, level by level, scope in SQL).
        // C.1b: its Redis cache, only when StudentAcademicCache:Enabled is true (off by default). The generation token in
        // platform.settings is always maintained (every academic write rotates it), whether the cache is on or off.
        services.AddScoped<ICacheGenerationStore, CacheGenerationStore>();
        StudentAcademicCacheOptions.Register(services, configuration);
        if (StudentAcademicCacheOptions.IsEnabled(configuration))
        {
            services.AddSingleton<StudentAcademicCache>();
            services.AddScoped<AcademicTreeReader>();
            services.AddScoped<IAcademicTreeReader, CachedAcademicTreeReader>();
        }
        else
        {
            services.AddScoped<IAcademicTreeReader, AcademicTreeReader>();
        }

        // L7a: the whole visible tree of one class (Student progress), uncached, with the same visibility rules.
        services.AddScoped<IVisibleClassTreeReader, AcademicTreeReader>();

        // S4.2: the reads of the real class scope (ClassAccessService, registered by AddApplication). The development
        // implementation that gave every signed-in session every class is removed (constraint 10).
        services.AddScoped<Application.Identity.Authorization.IClassAccessReadQueries, ClassAccessReadQueries>();

        // S4.3: class-access management (writes under the target's row lock) and its reads.
        services.AddScoped<Application.Identity.ClassAccess.IClassAccessRepository, ClassAccessRepository>();
        services.AddScoped<Application.Identity.ClassAccess.IClassAccessManagementReadQueries, ClassAccessManagementReadQueries>();
        SessionLifetimeOptions.Register(services, configuration);
        AccountTokenOptions.Register(services, configuration);
        services.AddEmail(configuration);

        services.AddRedis(redisConnectionString);
        services.AddLocalizationSettings(configuration);
        services.AddPlatformDataProtection(configuration);

        return services;
    }

    /// <summary>
    /// The startup check that the code permission catalog matches <c>identity.permissions</c> (S2.1b, R5). Only the
    /// API registers it: it authorizes requests, the Worker does not. Not run in the bootstrap command mode or by
    /// the EF tools, which never start hosted services.
    /// </summary>
    public static IServiceCollection AddPermissionCatalogStartupCheck(this IServiceCollection services)
    {
        services.AddHostedService<Identity.Authorization.PermissionCatalogStartupCheck>();
        return services;
    }

    /// <summary>
    /// C.1b: a new Student academic cache generation at API startup (covers data changed outside the API, such as a
    /// migration). Only the API registers it; a database that is unreachable at startup is logged, never fatal.
    /// </summary>
    public static IServiceCollection AddCacheGenerationStartupRotation(this IServiceCollection services)
    {
        services.AddHostedService<CacheGenerationStartupRotation>();
        return services;
    }

    /// <summary>
    /// Adds readiness checks for infrastructure dependencies (tagged <see cref="ReadyHealthCheckTag"/>).
    /// </summary>
    public static IHealthChecksBuilder AddInfrastructureHealthChecks(this IHealthChecksBuilder builder)
    {
        return builder
            .AddDbContextCheck<AppDbContext>("postgres", tags: [ReadyHealthCheckTag])
            .AddCheck<RedisHealthCheck>("redis", tags: [ReadyHealthCheckTag]);
    }

    /// <summary>
    /// One shared <see cref="IConnectionMultiplexer"/> per process, as StackExchange.Redis recommends.
    /// It is created on first use and, with <c>AbortOnConnectFail = false</c>, never blocks startup:
    /// it keeps reconnecting in the background while <c>/health/ready</c> reports Redis as unhealthy.
    /// </summary>
    private static void AddRedis(this IServiceCollection services, string connectionString)
    {
        var options = ConfigurationOptions.Parse(connectionString);
        options.AbortOnConnectFail = false;

        services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(options));
    }

    /// <summary>
    /// Localization settings: an in-memory store (request path, never blocks on the database) refreshed
    /// in the background. Requires <c>Localization:DefaultLanguage</c> (<c>bn</c> or <c>en</c>).
    /// </summary>
    private static void AddLocalizationSettings(this IServiceCollection services, IConfiguration configuration)
    {
        var defaultLanguage = configuration["Localization:DefaultLanguage"];
        if (!SupportedLanguages.IsSupported(defaultLanguage))
        {
            throw new InvalidOperationException(
                $"Localization:DefaultLanguage must be one of: {string.Join(", ", SupportedLanguages.All.Select(l => l.Code))}. " +
                "Set it in appsettings.json or as Localization__DefaultLanguage.");
        }

        var refreshSeconds = int.TryParse(configuration["Localization:RefreshIntervalSeconds"], out var seconds) && seconds > 0
            ? seconds
            : 60;

        services.AddSingleton(new LocalizationConfiguration(defaultLanguage!, TimeSpan.FromSeconds(refreshSeconds)));
        services.AddSingleton<LocalizationSettingsStore>();
        services.AddSingleton<ILocalizationSettingsReader>(sp => sp.GetRequiredService<LocalizationSettingsStore>());
        services.AddHostedService<LocalizationSettingsRefreshService>();
    }

    /// <summary>
    /// G1 finding N1: the Worker's localization refresh is read-only and logs sanitized failures. It replaces the
    /// <see cref="LocalizationConfiguration"/> registered by <see cref="AddInfrastructure"/> (so it must run after it) with
    /// one that does not seed and does not log exception details. The API keeps seeding the setting. Called only from the
    /// Worker's composition (<see cref="Hosting.WorkerHost"/>); it fails if the configuration is not registered exactly once.
    /// </summary>
    internal static IServiceCollection UseReadOnlyLocalizationRefresh(this IServiceCollection services)
    {
        var registered = services.Single(descriptor => descriptor.ServiceType == typeof(LocalizationConfiguration));
        var configuration = registered.ImplementationInstance as LocalizationConfiguration
            ?? throw new InvalidOperationException("The localization configuration must be registered as an instance.");

        services.Remove(registered);
        services.AddSingleton(configuration with { SeedsDefaultLanguage = false, LogsExceptionDetails = false });
        return services;
    }

    private static string GetRequiredConnectionString(IConfiguration configuration, string name)
    {
        var connectionString = configuration.GetConnectionString(name);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{name}' is not configured. " +
                $"Set ConnectionStrings__{name} as an environment variable or with 'dotnet user-secrets'.");
        }

        return connectionString;
    }
}

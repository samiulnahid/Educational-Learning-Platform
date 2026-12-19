using System.Net;
using System.Text.RegularExpressions;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Content.Assets.Objects;
using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Application.Content.Videos.StatusSync;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Notification;
using LearningPlatform.Application.Notification.Dispatch;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Content;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Domain.Notification;
using LearningPlatform.Infrastructure.Hosting;
using LearningPlatform.Infrastructure.Platform.Localization;
using LearningPlatform.Infrastructure.Video;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using LearningPlatform.IntegrationTests.Platform;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Notification;

/// <summary>
/// G1-6a: own PostgreSQL and Redis containers. The proposed migration model: the roles provisioned (S4b-1 script), every
/// EF Core migration and the Hangfire installer run as lp_migrator with SET ROLE lp_schema_owner, so the NOLOGIN schema
/// owner owns every object (no ownership transfer); then the PROPOSED Worker grants. A second database,
/// <see cref="Template"/>, is prepared the same way but WITHOUT the Worker grants: the script's fail-closed tests copy
/// it. Everything is disposable; nothing here is approved for any real environment.
/// </summary>
public sealed class WorkerGrantsApiFactory : ContainersApiFactory
{
    public const string Template = "g16_template";

    public string WorkerConnectionString { get; private set; } = string.Empty;

    public string RedisConnectionString => RedisContainer is { } redis
        ? $"{redis.Hostname}:{redis.GetMappedPublicPort(6379)}"
        : ApiFactory.UnreachableRedis;

    public string Superuser => new NpgsqlConnectionStringBuilder(PostgresConnectionString).Username!;

    protected override Task MigrateDatabaseAsync() => HangfireScripts.MigrateAsSchemaOwnerAndInstallAsync(
        PostgresContainer, PostgresContainer.GetConnectionString(), WorkerHangfireApiFactory.Database);

    protected override async Task OnMigratedAsync()
    {
        var superuser = PostgresContainer.GetConnectionString();
        await HangfireScripts.ApplyProposedWorkerGrantsAsync(PostgresContainer, WorkerHangfireApiFactory.Database, Superuser);
        WorkerConnectionString = HangfireScripts.As(superuser, "lp_worker", HangfireScripts.SetTestPassword(superuser, "lp_worker"));

        HangfireScripts.CreateDatabase(superuser, Template);
        await HangfireScripts.MigrateAsSchemaOwnerAndInstallAsync(PostgresContainer, superuser, Template);
    }
}

/// <summary>
/// G1-6a, the Worker's least-privilege database grants (PROPOSED / NOT APPROVED FOR DEPLOYMENT;
/// database/scripts/roles/grant-g1-6-worker.PROPOSED.sql), against a real database with the Worker connected as
/// <c>lp_worker</c> (never a superuser):
/// <list type="bullet">
/// <item>the exact privilege inventory, the ownership model and the absence of everything else;</item>
/// <item>every Worker database operation succeeds with exactly these grants (outbox statements, token check, recipient
/// lookup, key ring, localization, readiness) and a real dispatch cycle sends;</item>
/// <item>every single proposed privilege is necessary: without it, at least one Worker operation is refused (42501);</item>
/// <item>without a required privilege the Worker fails closed (nothing sent, the message unchanged, not ready);</item>
/// <item>lp_worker cannot run DDL, write outside the outbox operations, or reach academic, content, audit, API-only or
/// extra Hangfire data;</item>
/// <item>the script refuses (changing nothing) every unexpected starting state, and a second run changes nothing.</item>
/// </list>
/// The Hangfire runtime privileges are unchanged (S4b-1) and keep their own tests in <see cref="WorkerHangfireTests"/>.
/// </summary>
[Collection(HangfireCollection.Name)]
public sealed class WorkerGrantsTests(WorkerGrantsApiFactory factory) : IClassFixture<WorkerGrantsApiFactory>
{
    private const string StoreCategory = "LearningPlatform.Infrastructure.Platform.Localization.LocalizationSettingsStore";

    /// <summary>The proposed inventory, written out independently of the script: "schema.table.column PRIVILEGE".</summary>
    private static readonly string[] ExpectedColumnPrivileges =
    [
        "identity.account_tokens.consumed_at SELECT",
        "identity.account_tokens.expires_at SELECT",
        "identity.account_tokens.purpose SELECT",
        "identity.account_tokens.token_hash SELECT",
        "identity.account_tokens.user_id SELECT",
        "identity.users.email SELECT",
        "identity.users.email_confirmed SELECT",
        "identity.users.full_name SELECT",
        "identity.users.id SELECT",
        "identity.users.is_deleted SELECT",
        "identity.users.has_password SELECT",
        "identity.users.preferred_language_code SELECT",
        "identity.users.role_id SELECT",
        "identity.users.status SELECT",
        "identity.users.suspended_until SELECT",
        "notification.outbox_messages.attempts SELECT",
        "notification.outbox_messages.attempts UPDATE",
        "notification.outbox_messages.claim_id SELECT",
        "notification.outbox_messages.claim_id UPDATE",
        "notification.outbox_messages.created_at SELECT",
        "notification.outbox_messages.expires_at SELECT",
        "notification.outbox_messages.id SELECT",
        "notification.outbox_messages.kind SELECT",
        "notification.outbox_messages.lease_until SELECT",
        "notification.outbox_messages.lease_until UPDATE",
        "notification.outbox_messages.next_attempt_at SELECT",
        "notification.outbox_messages.next_attempt_at UPDATE",
        "notification.outbox_messages.protected_payload SELECT",
        "notification.outbox_messages.protected_payload UPDATE",
        "notification.outbox_messages.recipient_user_id SELECT",
        "notification.outbox_messages.status SELECT",
        "notification.outbox_messages.status UPDATE",
        "notification.outbox_messages.status_changed_at UPDATE",
        "platform.data_protection_keys.friendly_name SELECT",
        "platform.data_protection_keys.id SELECT",
        "platform.data_protection_keys.xml SELECT",
        "platform.languages.code SELECT",
        "platform.languages.english_name SELECT",
        "platform.languages.is_enabled SELECT",
        "platform.languages.native_name SELECT",
        "platform.languages.sort_order SELECT",
        "platform.settings.key SELECT",
        "platform.settings.value SELECT",
    ];

    private static readonly string[] GrantedTables =
    [
        "identity.account_tokens", "identity.users", "notification.outbox_messages",
        "platform.data_protection_keys", "platform.languages", "platform.settings",
    ];

    private const string LpWorkerColumnPrivileges = """
        SELECT n.nspname || '.' || c.relname || '.' || a.attname || ' ' || x.privilege_type
               || CASE WHEN x.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END
          FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
         CROSS JOIN LATERAL aclexplode(a.attacl) x
         WHERE x.grantee = 'lp_worker'::regrole AND n.nspname <> 'hangfire'
        """;

    /// <summary>Every ACL entry of lp_worker in a database (database, schemas, relations, columns, functions, defaults).</summary>
    private const string LpWorkerAclSnapshot = """
        SELECT 'db ' || x.privilege_type FROM pg_database d CROSS JOIN LATERAL aclexplode(d.datacl) x
         WHERE d.datname = current_database() AND x.grantee = 'lp_worker'::regrole
        UNION ALL
        SELECT 'schema ' || n.nspname || ' ' || x.privilege_type FROM pg_namespace n CROSS JOIN LATERAL aclexplode(n.nspacl) x
         WHERE x.grantee = 'lp_worker'::regrole
        UNION ALL
        SELECT 'rel ' || c.oid::regclass::text || ' ' || x.privilege_type FROM pg_class c CROSS JOIN LATERAL aclexplode(c.relacl) x
         WHERE x.grantee = 'lp_worker'::regrole
        UNION ALL
        SELECT 'col ' || c.oid::regclass::text || '.' || a.attname || ' ' || x.privilege_type
          FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid CROSS JOIN LATERAL aclexplode(a.attacl) x
         WHERE x.grantee = 'lp_worker'::regrole
        UNION ALL
        SELECT 'fn ' || p.oid::regprocedure::text || ' ' || x.privilege_type FROM pg_proc p CROSS JOIN LATERAL aclexplode(p.proacl) x
         WHERE x.grantee = 'lp_worker'::regrole
        UNION ALL
        SELECT 'default ' || d.defaclobjtype::text || ' ' || x.privilege_type FROM pg_default_acl d CROSS JOIN LATERAL aclexplode(d.defaclacl) x
         WHERE x.grantee = 'lp_worker'::regrole
        ORDER BY 1
        """;

    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    // ------------------------------------------------------------------ inventory and ownership

    [Fact]
    public void TheProposedGrants_GiveLpWorkerExactlyTheInventory_AndNothingElseOutsideHangfire()
    {
        Assert.Equal(ExpectedColumnPrivileges.Order(StringComparer.Ordinal), _db.Column(LpWorkerColumnPrivileges).Order(StringComparer.Ordinal));

        // No table-level privilege outside schema hangfire, for lp_worker or PUBLIC.
        Assert.Empty(_db.Column("""
            SELECT c.oid::regclass::text || ' ' || x.privilege_type FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
             CROSS JOIN LATERAL aclexplode(c.relacl) x
             WHERE n.nspname NOT IN ('hangfire', 'pg_catalog', 'information_schema') AND (x.grantee = 'lp_worker'::regrole OR x.grantee = 0)
            """));

        // Schemas: USAGE on the four application schemas and hangfire, nothing else (no CREATE anywhere).
        Assert.Equal(
            ["content USAGE", "hangfire USAGE", "identity USAGE", "notification USAGE", "platform USAGE"],
            _db.Column("SELECT n.nspname || ' ' || x.privilege_type FROM pg_namespace n CROSS JOIN LATERAL aclexplode(n.nspacl) x WHERE x.grantee = 'lp_worker'::regrole ORDER BY 1"));
        Assert.Empty(_db.Column("SELECT nspname FROM pg_namespace WHERE has_schema_privilege('lp_worker', oid, 'CREATE')"));
        Assert.Empty(_db.Column("""
            SELECT nspname FROM pg_namespace
             WHERE has_schema_privilege('lp_worker', oid, 'USAGE')
               AND nspname NOT IN ('content', 'hangfire', 'identity', 'notification', 'platform', 'public', 'pg_catalog', 'information_schema')
               AND nspname NOT LIKE 'pg\_%'
            """));

        // Database: CONNECT only (explicit); never CREATE.
        Assert.Equal(["CONNECT"], _db.Column(
            "SELECT x.privilege_type FROM pg_database d CROSS JOIN LATERAL aclexplode(d.datacl) x WHERE d.datname = current_database() AND x.grantee = 'lp_worker'::regrole"));
        Assert.Equal("False", _db.Single("SELECT has_database_privilege('lp_worker', current_database(), 'CREATE')"));

        // No attribute, membership, ownership or default privilege outside hangfire; function privileges: EXECUTE on the
        // five OB-61 object tracking functions only (never grantable).
        Assert.Equal("false|false|false|false|false|true", _db.Single(
            "SELECT rolsuper || '|' || rolcreatedb || '|' || rolcreaterole || '|' || rolreplication || '|' || rolbypassrls || '|' || rolcanlogin FROM pg_roles WHERE rolname = 'lp_worker'"));
        Assert.Equal("0", _db.Single("SELECT count(*) FROM pg_auth_members WHERE member = 'lp_worker'::regrole OR roleid = 'lp_worker'::regrole"));
        Assert.Equal("0", _db.Single("""
            SELECT (SELECT count(*) FROM pg_namespace WHERE nspowner = 'lp_worker'::regrole)
                 + (SELECT count(*) FROM pg_class WHERE relowner = 'lp_worker'::regrole)
                 + (SELECT count(*) FROM pg_proc WHERE proowner = 'lp_worker'::regrole)
                 + (SELECT count(*) FROM pg_type WHERE typowner = 'lp_worker'::regrole)
                 + (SELECT count(*) FROM pg_database WHERE datdba = 'lp_worker'::regrole)
            """));
        Assert.Equal(
            WorkerFunctionPrivileges,
            _db.Column("SELECT p.oid::regprocedure::text || ' ' || x.privilege_type || CASE WHEN x.is_grantable THEN ' GRANTABLE' ELSE '' END FROM pg_proc p CROSS JOIN LATERAL aclexplode(p.proacl) x WHERE x.grantee = 'lp_worker'::regrole ORDER BY 1"));
        Assert.Empty(_db.Column("""
            SELECT coalesce(n.nspname, '*') FROM pg_default_acl d LEFT JOIN pg_namespace n ON n.oid = d.defaclnamespace
             CROSS JOIN LATERAL aclexplode(d.defaclacl) x
             WHERE d.defaclrole = 'lp_worker'::regrole OR (x.grantee = 'lp_worker'::regrole AND coalesce(n.nspname, '') <> 'hangfire')
            """));
    }

    // ------------------------------------------------------------------ the migration identity (proposed model)

    [Fact]
    public async Task TheMigrations_RanAsLpMigratorActingAsTheSchemaOwner_WhichOwnsEveryApplicationAndHangfireObject()
    {
        // Every migration of this build is recorded, applied by the fixture as lp_migrator with SET ROLE lp_schema_owner.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var migrations = scope.ServiceProvider.GetRequiredService<LearningPlatform.Infrastructure.Persistence.AppDbContext>().Database.GetMigrations().ToList();
            Assert.Contains("20261204150903_Identity_HasPassword", migrations);
            Assert.Equal(migrations, _db.Column("SELECT migration_id FROM public.__ef_migrations_history ORDER BY migration_id"));
        }

        Assert.Equal("False", _db.Single("SELECT rolcanlogin FROM pg_roles WHERE rolname = 'lp_schema_owner'"));
        Assert.Equal("lp_schema_owner", _db.Single("SELECT pg_get_userbyid(relowner) FROM pg_class WHERE oid = 'public.__ef_migrations_history'::regclass"));
        Assert.Equal(7, _db.Column(
            "SELECT nspname FROM pg_namespace WHERE nspname IN ('academic', 'audit', 'content', 'hangfire', 'identity', 'notification', 'platform') AND nspowner = 'lp_schema_owner'::regrole").Count);
        Assert.Empty(_db.Column("""
            WITH app AS (SELECT oid FROM pg_namespace
                          WHERE nspname IN ('academic', 'audit', 'content', 'hangfire', 'identity', 'notification', 'platform'))
            SELECT 'relation ' || c.oid::regclass || ' ' || pg_get_userbyid(c.relowner) FROM pg_class c
             WHERE (c.relnamespace IN (SELECT oid FROM app) OR c.oid = 'public.__ef_migrations_history'::regclass)
               AND c.relowner <> 'lp_schema_owner'::regrole
            UNION ALL
            SELECT 'function ' || p.oid::regprocedure || ' ' || pg_get_userbyid(p.proowner) FROM pg_proc p
             WHERE p.pronamespace IN (SELECT oid FROM app) AND p.proowner <> 'lp_schema_owner'::regrole
            UNION ALL
            SELECT 'type ' || t.oid::regtype || ' ' || pg_get_userbyid(t.typowner) FROM pg_type t
             WHERE t.typnamespace IN (SELECT oid FROM app) AND t.typowner <> 'lp_schema_owner'::regrole
            """));
        Assert.NotEqual("0", _db.Single("SELECT count(*) FROM pg_class WHERE relnamespace = 'hangfire'::regnamespace AND relowner = 'lp_schema_owner'::regrole"));

        // The login identities own nothing at all; lp_migrator acts as the owner only through SET (INHERIT FALSE).
        foreach (var role in new[] { "lp_migrator", "lp_api", "lp_worker" })
        {
            Assert.Equal("0", _db.Single($"""
                SELECT (SELECT count(*) FROM pg_namespace WHERE nspowner = '{role}'::regrole)
                     + (SELECT count(*) FROM pg_class WHERE relowner = '{role}'::regrole)
                     + (SELECT count(*) FROM pg_proc WHERE proowner = '{role}'::regrole)
                     + (SELECT count(*) FROM pg_type WHERE typowner = '{role}'::regrole)
                """));
        }

        Assert.Equal("false|true|false", _db.Single("""
            SELECT admin_option || '|' || set_option || '|' || inherit_option FROM pg_auth_members
             WHERE roleid = 'lp_schema_owner'::regrole AND member = 'lp_migrator'::regrole
            """));
        // OB-61, L3.1 and L3.2a B2: exactly the fourteen approved SECURITY DEFINER functions, owned by the schema owner, hardened, not PUBLIC.
        Assert.Equal(
            ApprovedDefinerFunctions,
            _db.Column("""
                SELECT p.oid::regprocedure::text || ' ' || pg_get_userbyid(p.proowner) || ' ' || array_to_string(p.proconfig, ';')
                       || CASE WHEN EXISTS (SELECT 1 FROM aclexplode(coalesce(p.proacl, acldefault('f', p.proowner))) x WHERE x.grantee = 0)
                               THEN ' PUBLIC' ELSE '' END
                  FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
                 WHERE p.prosecdef AND n.nspname NOT IN ('pg_catalog', 'information_schema') ORDER BY 1
                """));
    }

    /// <summary>OB-61, L3.1 and L3.2a B2: the approved SECURITY DEFINER functions (signature, owner, settings; never PUBLIC).</summary>
    internal static readonly string[] ApprovedDefinerFunctions =
    [
        .. new[]
        {
            "content.claim_asset_objects(integer)",
            "content.claim_video_status_checks(integer)",
            "content.complete_asset_object_delete(text,uuid)",
            "content.complete_asset_object_purge(text,uuid)",
            "content.complete_asset_object_release(text)",
            "content.quarantine_asset_object(text)",
            "content.quarantine_inconsistent_asset_objects()",
            "content.record_asset_object_failure(text,uuid,text)",
            "content.record_video_status(uuid,text,text,timestamp with time zone,bigint,integer,text,timestamp with time zone)",
            "content.record_video_status_check(uuid,uuid,text,bigint,integer,text,timestamp with time zone,text,text)",
            "content.reserve_asset_object(text,interval)",
            "content.retire_unwritten_asset_object(text)",
            "content.version_assets_attach_object()",
            "content.version_assets_release_object()",
        }.Select(signature => $"{signature} lp_schema_owner search_path=pg_catalog, pg_temp"),
    ];

    /// <summary>
    /// OB-61 and L3.2a B2: the Worker's function privileges (the five cleanup functions and the two video status check
    /// functions; never content.record_video_status).
    /// </summary>
    private static readonly string[] WorkerFunctionPrivileges =
    [
        "content.claim_asset_objects(integer) EXECUTE",
        "content.claim_video_status_checks(integer) EXECUTE",
        "content.complete_asset_object_delete(text,uuid) EXECUTE",
        "content.complete_asset_object_purge(text,uuid) EXECUTE",
        "content.quarantine_inconsistent_asset_objects() EXECUTE",
        "content.record_asset_object_failure(text,uuid,text) EXECUTE",
        "content.record_video_status_check(uuid,uuid,text,bigint,integer,text,timestamp with time zone,text,text) EXECUTE",
    ];

    public static TheoryData<string> Ddl => new()
    {
        "CREATE SCHEMA g16_probe",
        "CREATE TABLE platform.g16_probe (id int)",
        "CREATE TABLE identity.g16_probe (id int)",
        "CREATE TABLE public.g16_probe (id int)",
        "CREATE TABLE hangfire.g16_probe (id int)",
        "ALTER TABLE identity.users ADD COLUMN g16_probe int",
        "ALTER TABLE notification.outbox_messages DROP COLUMN kind",
        "DROP TABLE platform.settings",
        "CREATE INDEX g16_probe ON identity.users (email)",
        "ALTER TABLE hangfire.job ADD COLUMN g16_probe int",
        "SET ROLE lp_schema_owner",
    };

    [Theory]
    [MemberData(nameof(Ddl))]
    public void TheRuntimeIdentities_CannotRunDdl_OrBecomeTheSchemaOwner(string ddl)
    {
        foreach (var role in new[] { "lp_api", "lp_worker" })
        {
            var connection = role == "lp_worker"
                ? factory.WorkerConnectionString
                : HangfireScripts.As(factory.PostgresConnectionString, role, HangfireScripts.SetTestPassword(factory.PostgresConnectionString, role));
            Assert.Equal($"{role}: 42501", $"{role}: {RolledBack(connection, ddl)}");
        }

        // lp_migrator itself has no DDL either: it creates objects only after SET ROLE lp_schema_owner.
        var migrator = HangfireScripts.As(factory.PostgresConnectionString, "lp_migrator", HangfireScripts.SetTestPassword(factory.PostgresConnectionString, "lp_migrator"));
        if (ddl.StartsWith("SET ROLE", StringComparison.Ordinal))
        {
            Assert.Null(RolledBack(migrator, ddl)); // its only power: acting as the owner, explicitly
        }
        else
        {
            Assert.Equal("lp_migrator: 42501", $"lp_migrator: {RolledBack(migrator, ddl)}");
        }
    }

    // ------------------------------------------------------------------ has_password instead of password_hash

    [Fact]
    public void LpWorker_ReadsHasPassword_ButNeverThePasswordHash()
    {
        Assert.Equal("True", _db.Single("SELECT has_column_privilege('lp_worker', 'identity.users', 'has_password', 'SELECT')"));
        foreach (var privilege in new[] { "SELECT", "INSERT", "UPDATE", "REFERENCES" })
        {
            Assert.Equal("False", _db.Single($"SELECT has_column_privilege('lp_worker', 'identity.users', 'password_hash', '{privilege}')"));
        }

        Assert.Null(AsWorkerRolledBack("SELECT has_password FROM identity.users"));
        foreach (var read in new[]
        {
            "SELECT password_hash FROM identity.users",
            "SELECT (password_hash IS NOT NULL) FROM identity.users",
            "SELECT id FROM identity.users WHERE password_hash IS NULL",
            "SELECT count(*) FILTER (WHERE password_hash <> '') FROM identity.users",
            "SELECT * FROM identity.users",
            "SELECT u FROM identity.users u",
        })
        {
            Assert.Equal($"{read}: 42501", $"{read}: {AsWorkerRolledBack(read)}");
        }
    }

    [Fact]
    public async Task HasPassword_FollowsEveryPasswordFlow_AndEfCoreReadsItBackAfterASave()
    {
        const string first = "first-Passw0rd!x", second = "second-Passw0rd!y", third = "third-Passw0rd!z";

        // Created with a password (the bootstrap path) and created by invitation (no password).
        var withPassword = await AccountsAsync((accounts, ct) => accounts.CreateWithPasswordAsync(NewAccount(true), first, ct));
        var invited = await AccountsAsync((accounts, ct) => accounts.CreateInvitedAsync(NewAccount(false), ct));
        Assert.Equal("true", HasPassword(withPassword.Value));
        Assert.Equal("false", HasPassword(invited.Value));

        // Accepting the invitation creates the password; EF Core reads the generated value back into the tracked entity.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<LearningPlatform.Infrastructure.Persistence.AppDbContext>();
            var user = await db.Users.SingleAsync(u => u.Id == invited.Value);
            Assert.False(db.Entry(user).Property<bool>(ApplicationUserConfigurationHasPassword).CurrentValue);
            var accepted = await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(ct =>
                scope.ServiceProvider.GetRequiredService<IUserAccountService>().AcceptInvitationAsync(invited.Value, first, ct));
            Assert.True(accepted.IsSuccess);
            Assert.True(db.Entry(user).Property<bool>(ApplicationUserConfigurationHasPassword).CurrentValue);
        }

        Assert.Equal("true", HasPassword(invited.Value));

        // A reset and a change replace the hash (remove, then add, in one transaction): the flag stays true.
        var hash = PasswordHash(invited.Value);
        Assert.True((await AccountsAsync((accounts, ct) => accounts.ResetPasswordAsync(invited.Value, second, ct))).IsSuccess);
        Assert.NotEqual(hash, PasswordHash(invited.Value));
        Assert.Equal("true", HasPassword(invited.Value));
        hash = PasswordHash(invited.Value);
        var changed = await AccountsAsync((accounts, ct) => accounts.ChangePasswordAsync(invited.Value, second, third, ct));
        Assert.Equal(PasswordChangeOutcome.Changed, changed.Outcome);
        Assert.NotEqual(hash, PasswordHash(invited.Value));
        Assert.Equal("true", HasPassword(invited.Value));

        // The expression itself: NULL and '' are "no password" (as !string.IsNullOrEmpty), any other value is a password.
        _db.Execute($"UPDATE identity.users SET password_hash = '' WHERE id = '{withPassword.Value}'");
        Assert.Equal("false", HasPassword(withPassword.Value));
        _db.Execute($"UPDATE identity.users SET password_hash = NULL WHERE id = '{withPassword.Value}'");
        Assert.Equal("false", HasPassword(withPassword.Value));
        _db.Execute($"UPDATE identity.users SET password_hash = 'x' WHERE id = '{withPassword.Value}'");
        Assert.Equal("true", HasPassword(withPassword.Value));

        // And for every account in the database.
        Assert.Equal("0", _db.Single(
            "SELECT count(*) FROM identity.users WHERE has_password IS DISTINCT FROM (password_hash IS NOT NULL AND password_hash <> '')"));
    }

    [Fact]
    public void HasPassword_CannotBeWrittenDirectly_ByAnyone()
    {
        // 428C9: a generated column only takes DEFAULT, even for the superuser and the owner ("s": stored generated).
        Assert.Equal("428C9", HangfireScripts.SqlState(factory.PostgresConnectionString, "UPDATE identity.users SET has_password = true WHERE false"));
        Assert.Equal("428C9", HangfireScripts.SqlState(factory.PostgresConnectionString, "INSERT INTO identity.users (id, has_password) VALUES (gen_random_uuid(), true)"));
        Assert.Equal("428C9", AsWorkerRolledBack("UPDATE identity.users SET has_password = true"));
        Assert.Equal("s", _db.Single("SELECT attgenerated::text FROM pg_attribute WHERE attrelid = 'identity.users'::regclass AND attname = 'has_password'"));
        Assert.Equal("true", _db.Single("SELECT attnotnull::text FROM pg_attribute WHERE attrelid = 'identity.users'::regclass AND attname = 'has_password'"));
    }

    [Fact]
    public async Task TheDispatchCheck_AsLpWorker_KeepsTheResetAndInvitationEligibilityRules()
    {
        // Reset: an account with a password and a confirmed email is eligible; an invited account (no password) is not.
        var member = await TestAccounts.CreateAsync(factory);
        var invited = (await AccountsAsync((accounts, ct) => accounts.CreateInvitedAsync(NewAccount(false), ct))).Value;
        var memberReset = await IssueAsync(member.Id, AccountTokenPurpose.PasswordReset);
        var invitedReset = await IssueAsync(invited, AccountTokenPurpose.PasswordReset);
        var invitation = await IssueAsync(invited, AccountTokenPurpose.Invitation);
        var memberInvitation = await IssueAsync(member.Id, AccountTokenPurpose.Invitation);

        Assert.Equal(member.Email, await RecipientAsync(member.Id, AccountTokenPurpose.PasswordReset, memberReset));
        Assert.Null(await RecipientAsync(invited, AccountTokenPurpose.PasswordReset, invitedReset)); // no password
        Assert.NotNull(await RecipientAsync(invited, AccountTokenPurpose.Invitation, invitation)); // still pending
        Assert.Null(await RecipientAsync(member.Id, AccountTokenPurpose.Invitation, memberInvitation)); // already accepted

        // A password alone (email still unconfirmed) also ends the invitation: the HasPassword rule, not only EmailConfirmed.
        _db.Execute($"UPDATE identity.users SET password_hash = 'x' WHERE id = '{invited}'");
        Assert.Null(await RecipientAsync(invited, AccountTokenPurpose.Invitation, invitation));
        // And a confirmed email without a password is still not eligible for a reset.
        _db.Execute($"UPDATE identity.users SET password_hash = NULL, email_confirmed = true WHERE id = '{invited}'");
        Assert.Null(await RecipientAsync(invited, AccountTokenPurpose.PasswordReset, invitedReset));
    }

    [Fact]
    public void KnownLimitation_PublicDatabaseDefaults_StillLetLpWorkerCreateTemporaryTables()
    {
        // Recorded, not accepted: PUBLIC keeps PostgreSQL's TEMPORARY default on the database (a database-wide M2 decision).
        Assert.Equal("True", _db.Single("SELECT has_database_privilege('lp_worker', current_database(), 'TEMPORARY')"));
        Assert.Null(AsWorkerRolledBack("CREATE TEMP TABLE g16_temp_probe (id int)"));
    }

    // ------------------------------------------------------------------ positive: every Worker path with exactly these grants

    [Fact]
    public async Task EveryWorkerDatabaseOperation_SucceedsAsLpWorker_WithExactlyTheProposedGrants()
    {
        var seed = await SeedAsync();

        var results = await RunEveryWorkerOperationAsync(seed);

        Assert.Equal(WorkerOperations.Order(StringComparer.Ordinal), results.Keys.Order(StringComparer.Ordinal));
        Assert.All(results, result => Assert.True(result.Value is null, $"{result.Key}: {result.Value}"));
    }

    /// <summary>
    /// L3.2a B2, review finding M2 (PR #21): the deployment path of a video status change. In this fixture the
    /// migrations ran as the schema owner, so the B2 functions are owned by lp_schema_owner (asserted, not assumed); the
    /// Worker connects as lp_worker with exactly the proposed grants and uses the production store. The record runs the
    /// nested content.record_video_status and the audit insert with the owner's rights, although lp_worker can execute
    /// neither directly. The video is reserved through the API with the fake provider (setup only).
    /// </summary>
    [Fact]
    public async Task AVideoStatusChange_AsLpWorker_ThroughTheSchemaOwnersFunctions_ChangesTheVideo_AndWritesOneAuditRow()
    {
        const string RecordVideoStatus =
            "content.record_video_status(uuid, text, text, timestamp with time zone, bigint, integer, text, timestamp with time zone)";
        const string CorrelationId = "m2probe0123456789abcdef01234567";
        const string TraceId = "4bf92f3577b34da6a3ce929d0e0e4736";
        var class6 = AcademicReferenceData.ClassId(6);

        // The ownership and privileges this test depends on.
        Assert.Equal(
            new[]
            {
                "lp_schema_owner|content.claim_video_status_checks(integer)|true",
                "lp_schema_owner|content.record_video_status(uuid,text,text,timestamp with time zone,bigint,integer,text,timestamp with time zone)|true",
                "lp_schema_owner|content.record_video_status_check(uuid,uuid,text,bigint,integer,text,timestamp with time zone,text,text)|true",
            },
            _db.Column("""
                SELECT pg_get_userbyid(p.proowner) || '|' || p.oid::regprocedure::text || '|' || p.prosecdef::text
                  FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
                 WHERE n.nspname = 'content' AND p.proname IN ('claim_video_status_checks', 'record_video_status_check', 'record_video_status')
                """).Order(StringComparer.Ordinal));
        // Table level (has_table_privilege) and any column (has_any_column_privilege, which also counts table level).
        Assert.Equal("false|true|true|false|false|false|false|false|false", _db.Single($"""
            SELECT has_function_privilege('lp_worker', '{RecordVideoStatus}', 'EXECUTE')::text
                   || '|' || has_function_privilege('lp_worker', 'content.claim_video_status_checks(integer)', 'EXECUTE')::text
                   || '|' || has_function_privilege('lp_worker', 'content.record_video_status_check(uuid, uuid, text, bigint, integer, text, timestamp with time zone, text, text)', 'EXECUTE')::text
                   || '|' || has_table_privilege('lp_worker', 'content.videos', 'SELECT, UPDATE')::text
                   || '|' || has_table_privilege('lp_worker', 'content.video_status_checks', 'SELECT, INSERT, UPDATE')::text
                   || '|' || has_table_privilege('lp_worker', 'audit.audit_logs', 'INSERT')::text
                   || '|' || has_any_column_privilege('lp_worker', 'content.videos', 'SELECT, INSERT, UPDATE, REFERENCES')::text
                   || '|' || has_any_column_privilege('lp_worker', 'content.video_status_checks', 'SELECT, INSERT, UPDATE, REFERENCES')::text
                   || '|' || has_any_column_privilege('lp_worker', 'audit.audit_logs', 'SELECT, INSERT, UPDATE, REFERENCES')::text
            """));

        // Setup through the API (superuser host, fake provider): an author with Class 6 reserves a video upload.
        await using var api = factory.WithWebHostBuilder(builder => builder.UseSetting("Video:Provider", VideoOptions.FakeProvider));
        await api.Services.GetRequiredService<LocalizationSettingsStore>().RefreshAsync();
        var client = new AcademicTestClient(api, factory.PostgresConnectionString);
        client.Db.Execute(
            "INSERT INTO identity.role_permissions (role_id, permission_id) " +
            $"VALUES ('{SystemRoles.AcademicAdminId}', '{Permissions.Catalog.Single(entry => entry.Code == Permissions.ContentAuthor).Id}') ON CONFLICT DO NOTHING");
        var author = await TestSessions.CreateAsync(api, SystemRoles.AcademicAdmin);
        var granter = await TestSessions.CreateAsync(api);
        TestClassAccess.Assign(client.Db, author, granter.UserId, class6);
        var subject = client.InsertSubject(class6, $"M2S{Random.Shared.Next(10000, 99999)}");
        var topic = client.InsertChild("topics", "chapter_id", client.InsertChild("chapters", "subject_id", subject));
        var language = _db.Single("SELECT value #>> '{}' FROM platform.settings WHERE key = 'localization.default_language'");
        var item = await AcademicTestClient.ReadAsync<ContentItemDetailResponse>(
            await client.SendAsync(HttpMethod.Post, "/api/v1/content/videos", author,
                new CreateVideoRequest("Topic", topic, [new(language, "Worker path", "What the lesson covers.")])),
            HttpStatusCode.Created);
        var version = item.Versions.Single(candidate => candidate.Number == 1);
        var reserved = await AcademicTestClient.ReadAsync<ContentVideoUploadResponse>(await client.SendAsync(
            HttpMethod.Post, $"/api/v1/content/videos/{item.Item.Id}/versions/{version.Id}/upload", author,
            new ReserveVideoUploadRequest(version.Version, 2_048)));
        var videoId = reserved.Video.Id;
        Assert.Equal($"AwaitingUpload|{version.Id}", _db.Single($"SELECT status || '|' || version_id FROM content.videos WHERE id = '{videoId}'"));

        // Only this video is due (any other pending video is made not due).
        _db.Execute($"""
            INSERT INTO content.video_status_checks (video_id, next_check_at)
            SELECT id, 'infinity' FROM content.videos
             WHERE status IN ('AwaitingUpload', 'Processing') AND provider_video_id IS NOT NULL AND id <> '{videoId}'
            ON CONFLICT (video_id) DO UPDATE SET claim_id = NULL, claimed_at = NULL, next_check_at = 'infinity'
            """);

        // The Worker, as lp_worker, through the production store: claim, then record Ready. In each scope the Worker's
        // own AppDbContext connection is opened first, its identity asserted, and the store then runs on that connection.
        using var host = BuildWorker();
        var at = DateTimeOffset.UtcNow;
        ClaimedVideoCheck claim;
        VideoCheckOutcome outcome;
        static async Task<IVideoStatusSyncStore> AsLpWorkerAsync(IServiceProvider services)
        {
            var db = services.GetRequiredService<LearningPlatform.Infrastructure.Persistence.AppDbContext>();
            await db.Database.OpenConnectionAsync();
            Assert.Equal("lp_worker|lp_worker", await db.Database
                .SqlQuery<string>($"SELECT session_user::text || '|' || current_user::text AS \"Value\"").SingleAsync());
            return services.GetRequiredService<IVideoStatusSyncStore>();
        }

        await using (var scope = host.Services.CreateAsyncScope())
        {
            claim = Assert.Single(await (await AsLpWorkerAsync(scope.ServiceProvider)).ClaimAsync(VideoStatusSyncSettings.MaxClaim));
        }

        Assert.Equal((videoId, VideoStatus.AwaitingUpload), (claim.VideoId, claim.Status));
        Assert.Equal(claim.ClaimId.ToString(), _db.Single($"SELECT claim_id FROM content.video_status_checks WHERE video_id = '{videoId}'"));
        await using (var scope = host.Services.CreateAsyncScope())
        {
            outcome = await (await AsLpWorkerAsync(scope.ServiceProvider)).RecordAsync(new VideoCheckResult(
                claim, new VideoStatusChange(videoId, VideoStatus.Ready, SizeBytes: 2_048, DurationSeconds: 600),
                at, CorrelationId, TraceId));
        }

        // Changed: the status, the released claim and exactly one audit row against the reservation version (D4).
        Assert.Equal(VideoCheckOutcome.Changed, outcome);
        Assert.Equal("Ready|2048|600", _db.Single($"SELECT status || '|' || size_bytes || '|' || duration_seconds FROM content.videos WHERE id = '{videoId}'"));
        Assert.Equal("true", _db.Single($"SELECT (claim_id IS NULL AND claimed_at IS NULL AND checked_at IS NOT NULL)::text FROM content.video_status_checks WHERE video_id = '{videoId}'"));
        const string Row = "FROM audit.audit_logs WHERE action = 'content.video_status_changed'";
        Assert.Equal("1", _db.Single($"SELECT count(*) {Row} AND changes ->> 'videoId' = '{videoId}'"));
        Assert.Equal(
            $"content_version|{version.Id}|Success|null|null|{CorrelationId}|null|null|true",
            _db.Single($"""
                SELECT entity_type || '|' || entity_id || '|' || outcome || '|' || coalesce(actor_user_id::text, 'null') || '|'
                       || coalesce(actor_role, 'null') || '|' || correlation_id || '|' || coalesce(ip_address, 'null') || '|'
                       || coalesce(user_agent, 'null') || '|' || (abs(extract(epoch FROM occurred_at - '{at:O}'::timestamptz)) < 0.001)::text
                  {Row} AND changes ->> 'videoId' = '{videoId}'
                """));
        Assert.Equal(
            $"AwaitingUpload|Ready|null|2048|600|{item.Item.Id}|{class6}|Topic|{topic}|Video|1|{TraceId}",
            _db.Single($"""
                SELECT changes ->> 'from' || '|' || (changes ->> 'to') || '|' || coalesce(changes ->> 'failureCode', 'null') || '|'
                       || (changes ->> 'sizeBytes') || '|' || (changes ->> 'durationSeconds') || '|' || (metadata ->> 'itemId') || '|'
                       || (metadata ->> 'classId') || '|' || (metadata ->> 'anchorKind') || '|' || (metadata ->> 'anchorId') || '|'
                       || (metadata ->> 'contentType') || '|' || (metadata ->> 'versionNumber') || '|' || (metadata ->> 'traceId')
                  {Row} AND changes ->> 'videoId' = '{videoId}'
                """));

        // The nested function stays out of lp_worker's reach: a direct call is still refused.
        Assert.Equal("42501", AsWorkerRolledBack($"SELECT * FROM content.record_video_status('{videoId}', 'Failed', NULL, NULL, NULL, NULL, 'ProviderError', now())"));
    }

    [Fact]
    public async Task EveryOutboxStatement_AsLpWorker_ChangesTheRowsItShould()
    {
        ResetOutbox();
        var now = DateTimeOffset.UtcNow.AddMinutes(5); // after every enqueue below, before every expiry
        using var host = BuildWorker();

        // Claim (Pending), release with a retry time, claim again, release unchanged, claim, dead-letter.
        var first = await SeedAsync();
        var claim = await ClaimAsync(host, now);
        Assert.Equal(first.MessageId, claim.MessageId);
        Assert.True(await OutboxAsync(host, (repository, ct) => repository.ReleaseAsync(claim, false, now, now, ct)));
        claim = await ClaimAsync(host, now);
        Assert.True(await OutboxAsync(host, (repository, ct) => repository.ReleaseAsync(claim, true, null, now, ct)));
        claim = await ClaimAsync(host, now);
        Assert.True(await OutboxAsync(host, (repository, ct) => repository.DeadLetterAsync(claim, true, now, ct)));
        Assert.Equal("DeadLettered|1", Message(first.MessageId, "status || '|' || attempts"));

        // Claim and cancel.
        var second = await SeedAsync();
        claim = await ClaimAsync(host, now);
        Assert.Equal(second.MessageId, claim.MessageId);
        Assert.True(await OutboxAsync(host, (repository, ct) => repository.CloseAsync(claim, OutboxMessageStatus.Cancelled, now, ct)));
        Assert.Equal("Cancelled|false", Message(second.MessageId, "status || '|' || (protected_payload IS NOT NULL)"));

        // Claim and mark sent (payload purged).
        var third = await SeedAsync();
        claim = await ClaimAsync(host, now);
        Assert.Equal(third.MessageId, claim.MessageId);
        Assert.True(await OutboxAsync(host, (repository, ct) => repository.MarkSentAsync(claim, now, ct)));
        Assert.Equal("Sent|false", Message(third.MessageId, "status || '|' || (protected_payload IS NOT NULL)"));

        // A takeover of a claim whose lease ran out.
        var fourth = await SeedAsync();
        var stale = await ClaimAsync(host, now);
        _db.Execute($"UPDATE notification.outbox_messages SET lease_until = now() - interval '1 minute' WHERE id = '{fourth.MessageId}'");
        var takeover = await ClaimAsync(host, now);
        Assert.Equal(fourth.MessageId, takeover.MessageId);
        Assert.NotEqual(stale.ClaimId, takeover.ClaimId);
        Assert.False(await OutboxAsync(host, (repository, ct) => repository.MarkSentAsync(stale, now, ct))); // fenced

        // The attempt limit and the expiry sweep.
        var fifth = await SeedAsync();
        _db.Execute($"UPDATE notification.outbox_messages SET attempts = {OutboxDispatchSettings.MaxAttempts} WHERE id = '{fifth.MessageId}'");
        Assert.Equal(1, await OutboxAsync(host, (repository, ct) => repository.DeadLetterExhaustedAsync(OutboxDispatchSettings.MaxAttempts, now, 10, ct)));
        _db.Execute($"""
            UPDATE notification.outbox_messages SET created_at = created_at - interval '2 hours', expires_at = created_at - interval '1 hour'
             WHERE id = '{fifth.MessageId}'
            """); // past its expiry (expires_at > created_at still holds)
        Assert.Equal(1, await OutboxAsync(host, (repository, ct) => repository.ExpireDueAsync(now, 10, ct)));
        Assert.Equal("Expired|false", Message(fifth.MessageId, "status || '|' || (protected_payload IS NOT NULL)"));

        var backlog = await OutboxAsync(host, (repository, ct) => repository.ReadBacklogAsync(now, ct));
        Assert.Equal(0, backlog.Due);
    }

    [Fact]
    public async Task ADispatchCycle_AsLpWorker_WithExactlyTheProposedGrants_SendsTheMessage_AndPurgesThePayload()
    {
        ResetOutbox();
        var seed = await SeedAsync();
        var emails = new CapturingEmailSender();
        using var host = BuildWorker(emails);

        var result = await DispatchAsync(host);

        Assert.Equal(OutboxDispatchStop.None, result.Stop);
        Assert.Equal(1, result.Sent);
        var email = emails.SingleTo(seed.Email);
        Assert.Contains(Uri.EscapeDataString(seed.Token), email.TextBody, StringComparison.Ordinal); // opened with the key ring
        Assert.Equal("Sent|false", Message(seed.MessageId, "status || '|' || (protected_payload IS NOT NULL)"));
    }

    [Fact]
    public async Task TheWorkerReadinessChecks_AsLpWorker_AreAllHealthy()
    {
        using var host = BuildWorker();

        var report = await ReadinessAsync(host);

        Assert.Equal(
            new[] { WorkerReadinessChecks.HangfireSchemaCheck, WorkerReadinessChecks.KeyRing, WorkerReadinessChecks.Postgres, WorkerReadinessChecks.Redis }
                .Order(StringComparer.Ordinal),
            report.Entries.Keys.Order(StringComparer.Ordinal));
        Assert.All(report.Entries, entry => Assert.True(entry.Value.Status == HealthStatus.Healthy, $"{entry.Key}: {entry.Value.Status}"));
    }

    // ------------------------------------------------------------------ necessity: every proposed privilege is used

    public static TheoryData<string, string> EveryProposedPrivilege()
    {
        var data = new TheoryData<string, string>();
        foreach (var entry in ExpectedColumnPrivileges)
        {
            var (column, privilege) = (entry[..entry.IndexOf(' ', StringComparison.Ordinal)], entry[(entry.IndexOf(' ', StringComparison.Ordinal) + 1)..]);
            var table = column[..column.LastIndexOf('.')];
            var name = column[(column.LastIndexOf('.') + 1)..];
            data.Add(entry, $"{privilege} ({name}) ON {table}");
        }

        foreach (var schema in new[] { "content", "identity", "notification", "platform" })
        {
            data.Add($"{schema} USAGE", $"USAGE ON SCHEMA {schema}");
        }

        foreach (var function in WorkerFunctionPrivileges)
        {
            data.Add(function, $"EXECUTE ON FUNCTION {function[..function.LastIndexOf(' ')]}");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryProposedPrivilege))]
    public async Task EachProposedPrivilege_IsNeeded_WithoutIt_AWorkerOperationIsRefused(string privilege, string grant)
    {
        var seed = await SeedAsync();
        _db.Execute($"REVOKE {grant} FROM lp_worker");
        Dictionary<string, string?> results;
        try
        {
            results = await RunEveryWorkerOperationAsync(seed);
        }
        finally
        {
            _db.Execute($"GRANT {grant} TO lp_worker");
        }

        var refused = results.Count(result => result.Value == "42501");
        Assert.True(refused > 0, $"Without {privilege} no Worker operation was refused: {string.Join(", ", results.Select(r => $"{r.Key}={r.Value ?? "ok"}"))}");
        Assert.Equal(ExpectedColumnPrivileges.Order(StringComparer.Ordinal), _db.Column(LpWorkerColumnPrivileges).Order(StringComparer.Ordinal));
    }

    // ------------------------------------------------------------------ fail closed: a required privilege missing

    [Fact]
    public async Task WithoutHasPassword_ADispatchCycle_SendsNothing_ConsumesNothing_AndReleasesTheMessageUnchanged()
    {
        ResetOutbox();
        var seed = await SeedAsync();
        var before = MessageState(seed.MessageId);
        var emails = new CapturingEmailSender();
        using var host = BuildWorker(emails);

        _db.Execute("REVOKE SELECT (has_password) ON identity.users FROM lp_worker");
        OutboxDispatchCycleResult result;
        try
        {
            result = await DispatchAsync(host);
        }
        finally
        {
            _db.Execute("GRANT SELECT (has_password) ON identity.users TO lp_worker");
        }

        Assert.Equal(OutboxDispatchStop.Failure, result.Stop);
        Assert.Empty(emails.Messages);
        Assert.Equal("Pending|0|true|true", Message(seed.MessageId, "status || '|' || attempts || '|' || (protected_payload IS NOT NULL) || '|' || (claim_id IS NULL)"));
        Assert.Equal(before.Payload, MessageState(seed.MessageId).Payload); // the payload is kept unchanged
        Assert.Equal("true", _db.Single($"SELECT bool_and(consumed_at IS NULL)::text FROM identity.account_tokens WHERE user_id = '{seed.UserId}'"));
    }

    [Fact]
    public async Task WithoutAnOutboxWriteColumn_ADispatchCycle_IsRefused_BeforeChangingAnything()
    {
        ResetOutbox();
        var seed = await SeedAsync();
        var before = MessageState(seed.MessageId);
        var emails = new CapturingEmailSender();
        using var host = BuildWorker(emails);

        _db.Execute("REVOKE UPDATE (status_changed_at) ON notification.outbox_messages FROM lp_worker");
        Exception? failure;
        try
        {
            failure = await Record.ExceptionAsync(() => DispatchAsync(host));
        }
        finally
        {
            _db.Execute("GRANT UPDATE (status_changed_at) ON notification.outbox_messages TO lp_worker");
        }

        Assert.Equal("42501", SqlStateOf(failure));
        Assert.Empty(emails.Messages);
        Assert.Equal(before, MessageState(seed.MessageId)); // every column unchanged
    }

    [Fact]
    public async Task WithoutTheKeyRingColumn_TheWorker_IsNotReady_SendsNothing_AndKeepsTheMessage()
    {
        ResetOutbox();
        var seed = await SeedAsync();
        var before = MessageState(seed.MessageId);
        var emails = new CapturingEmailSender();

        _db.Execute("REVOKE SELECT (xml) ON platform.data_protection_keys FROM lp_worker");
        HealthReport report;
        OutboxDispatchCycleResult result;
        try
        {
            using (var probe = BuildWorker())
            {
                report = await ReadinessAsync(probe);
            }

            using var host = BuildWorker(emails);
            result = await DispatchAsync(host);
        }
        finally
        {
            _db.Execute("GRANT SELECT (xml) ON platform.data_protection_keys TO lp_worker");
        }

        Assert.Equal(HealthStatus.Unhealthy, report.Entries[WorkerReadinessChecks.KeyRing].Status);
        Assert.Equal(HealthStatus.Healthy, report.Entries[WorkerReadinessChecks.Postgres].Status);
        Assert.Equal(OutboxDispatchStop.KeyRingUnavailable, result.Stop);
        Assert.Equal(0, result.Sent);
        Assert.Empty(emails.Messages);
        var after = MessageState(seed.MessageId);
        Assert.Equal("Pending", after.Status);
        Assert.Equal(before.Attempts, after.Attempts); // the attempt was given back
        Assert.Equal(before.Payload, after.Payload); // never purged
    }

    // ------------------------------------------------------------------ negative: what lp_worker cannot do

    public static TheoryData<string, string> Forbidden => new()
    {
        // DDL and identities.
        { "create a schema", "CREATE SCHEMA g16_probe" },
        { "create a table in platform", "CREATE TABLE platform.g16_probe (id int)" },
        { "create a table in notification", "CREATE TABLE notification.g16_probe (id int)" },
        { "create a table in identity", "CREATE TABLE identity.g16_probe (id int)" },
        { "create a table in public", "CREATE TABLE public.g16_probe (id int)" },
        { "create a table in hangfire", "CREATE TABLE hangfire.g16_probe (id int)" },
        { "create a function", "CREATE FUNCTION platform.g16_probe() RETURNS int LANGUAGE sql AS 'SELECT 1'" },
        { "alter the outbox", "ALTER TABLE notification.outbox_messages ADD COLUMN g16_probe int" },
        { "drop the settings", "DROP TABLE platform.settings" },
        { "index the users", "CREATE INDEX g16_probe ON identity.users (email)" },
        { "alter a hangfire table", "ALTER TABLE hangfire.job ADD COLUMN g16_probe int" },
        { "index a hangfire table", "CREATE INDEX g16_probe ON hangfire.job (createdat)" },
        { "drop a hangfire table", "DROP TABLE hangfire.lock" },
        { "create a role", "CREATE ROLE g16_probe" },
        { "become the schema owner", "SET ROLE lp_schema_owner" },
        { "become the api", "SET ROLE lp_api" },
        { "become the migrator", "SET ROLE lp_migrator" },
        { "read server files", "SELECT pg_read_file('/etc/hostname')" },
        { "run a server program", "COPY (SELECT 1) TO PROGRAM 'true'" },

        // The outbox: only the state columns may change; no insert, delete or truncate; status_changed_at is write-only.
        { "insert into the outbox", "INSERT INTO notification.outbox_messages (id) VALUES (gen_random_uuid())" },
        { "delete from the outbox", "DELETE FROM notification.outbox_messages" },
        { "truncate the outbox", "TRUNCATE notification.outbox_messages" },
        { "rewrite an outbox id", "UPDATE notification.outbox_messages SET id = id" },
        { "rewrite an outbox kind", "UPDATE notification.outbox_messages SET kind = kind" },
        { "redirect an outbox message", "UPDATE notification.outbox_messages SET recipient_user_id = recipient_user_id" },
        { "extend an outbox expiry", "UPDATE notification.outbox_messages SET expires_at = expires_at" },
        { "rewrite an outbox creation time", "UPDATE notification.outbox_messages SET created_at = created_at" },
        { "read the outbox change time", "SELECT status_changed_at FROM notification.outbox_messages" },
        { "read whole outbox rows", "SELECT * FROM notification.outbox_messages" },
        { "lock the outbox table", "LOCK TABLE notification.outbox_messages IN ACCESS EXCLUSIVE MODE" },

        // Identity: reads of the listed columns only, no writes.
        { "read password hashes", "SELECT password_hash FROM identity.users" },
        { "test password hashes", "SELECT id FROM identity.users WHERE password_hash IS NULL" },
        { "derive from password hashes", "SELECT (password_hash IS NOT NULL AND password_hash <> '') FROM identity.users" },
        { "read security stamps", "SELECT security_stamp FROM identity.users" },
        { "read phone numbers", "SELECT phone_number FROM identity.users" },
        { "read normalized emails", "SELECT normalized_email FROM identity.users" },
        { "read whole user rows", "SELECT * FROM identity.users" },
        { "change a user", "UPDATE identity.users SET status = status" },
        { "insert a user", "INSERT INTO identity.users (id) VALUES (gen_random_uuid())" },
        { "delete a user", "DELETE FROM identity.users" },
        { "read token ids", "SELECT id FROM identity.account_tokens" },
        { "read token creation times", "SELECT created_at FROM identity.account_tokens" },
        { "consume a token", "UPDATE identity.account_tokens SET consumed_at = now()" },
        { "insert a token", "INSERT INTO identity.account_tokens (id) VALUES (gen_random_uuid())" },
        { "delete a token", "DELETE FROM identity.account_tokens" },

        // Platform: reads only.
        { "change a setting", "UPDATE platform.settings SET value = value" },
        { "insert a setting", "INSERT INTO platform.settings (key, value, updated_at) VALUES ('g16', '1', now())" },
        { "delete a setting", "DELETE FROM platform.settings" },
        { "read setting authors", "SELECT updated_by FROM platform.settings" },
        { "change a language", "UPDATE platform.languages SET is_enabled = is_enabled" },
        { "insert a language", "INSERT INTO platform.languages (code) VALUES ('xx')" },
        { "add a data protection key", "INSERT INTO platform.data_protection_keys (friendly_name, xml) VALUES ('g16', '<key/>')" },
        { "change a data protection key", "UPDATE platform.data_protection_keys SET xml = xml" },
        { "delete data protection keys", "DELETE FROM platform.data_protection_keys" },

        // Hangfire beyond the S4b-1 runtime grants; the migrations history.
        { "change the hangfire schema version", "UPDATE hangfire.\"schema\" SET version = version" },
        { "truncate hangfire jobs", "TRUNCATE hangfire.job" },
        { "read the migrations history", "SELECT * FROM public.__ef_migrations_history" },
        { "write the migrations history", "DELETE FROM public.__ef_migrations_history" },

        // L3.2a B2: only the two status check functions; never the API's unaudited status function, a video, the check
        // table or the audit log directly (decision A4).
        { "call the API's unaudited status function", "SELECT * FROM content.record_video_status('00000000-0000-0000-0000-000000000001', 'Ready', NULL, NULL, 1, 1, NULL, now())" },
        { "change a video", "UPDATE content.videos SET status = status" },
        { "read the videos", "SELECT id FROM content.videos" },
        { "read the status checks", "SELECT video_id FROM content.video_status_checks" },
        { "change the status checks", "UPDATE content.video_status_checks SET next_check_at = now()" },
        { "write an audit row", "INSERT INTO audit.audit_logs (id, occurred_at, action, outcome) VALUES (gen_random_uuid(), now(), 'x.y', 'Success')" },
    };

    [Theory]
    [MemberData(nameof(Forbidden))]
    public void LpWorker_IsRefused(string what, string sql)
    {
        Assert.True(AsWorkerRolledBack(sql) == "42501", $"lp_worker was not refused: {what}");
    }

    [Fact]
    public void LpWorker_CannotReachAnyOtherApplicationRelation_AcademicContentAuditOrApiOnly()
    {
        var relations = _db.Rows("""
            SELECT n.nspname, c.oid::regclass::text FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
             WHERE c.relkind IN ('r', 'p', 'v', 'm', 'f')
               AND n.nspname NOT IN ('hangfire', 'pg_catalog', 'information_schema') AND n.nspname NOT LIKE 'pg\_%'
            ORDER BY 2
            """);
        var others = relations.Where(row => !GrantedTables.Contains(row[1])).ToList();

        // The probe covers every other application schema (academic, content, audit) and the API-only identity tables
        // (schemas platform and notification hold only granted tables).
        foreach (var schema in new[] { "academic", "audit", "content", "identity" })
        {
            Assert.Contains(others, row => row[0] == schema);
        }

        foreach (var row in others)
        {
            var relation = row[1];
            Assert.True(AsWorkerRolledBack($"SELECT 1 FROM {relation} LIMIT 1") == "42501", $"lp_worker can read {relation}");
            foreach (var privilege in new[] { "SELECT", "INSERT", "UPDATE", "REFERENCES" })
            {
                Assert.Equal("False", _db.Single($"SELECT has_any_column_privilege('lp_worker', '{relation}', '{privilege}')"));
            }

            foreach (var privilege in new[] { "DELETE", "TRUNCATE", "TRIGGER" })
            {
                Assert.Equal("False", _db.Single($"SELECT has_table_privilege('lp_worker', '{relation}', '{privilege}')"));
            }
        }

        foreach (var schema in new[] { "academic", "audit" })
        {
            Assert.Equal("False", _db.Single($"SELECT has_schema_privilege('lp_worker', '{schema}', 'USAGE')"));
        }

        // OB-61: USAGE on content is granted on purpose (it only lets lp_worker call its five cleanup functions); every
        // content relation is still refused above, and the schema gives nothing more.
        Assert.Equal("True", _db.Single("SELECT has_schema_privilege('lp_worker', 'content', 'USAGE')"));
        Assert.Equal("False", _db.Single("SELECT has_schema_privilege('lp_worker', 'content', 'CREATE')"));
    }

    [Fact]
    public void LpWorker_CannotPassAnyPrivilegeOn()
    {
        // No grant option: a GRANT by lp_worker gives nothing (PostgreSQL warns instead of failing).
        Assert.Null(AsWorkerRolledBack("GRANT SELECT (id) ON notification.outbox_messages TO lp_api", commit: true));
        Assert.Equal("False", _db.Single("SELECT has_column_privilege('lp_api', 'notification.outbox_messages', 'id', 'SELECT')"));
        Assert.Equal("False", _db.Single("SELECT has_schema_privilege('lp_api', 'notification', 'USAGE')"));
    }

    // ------------------------------------------------------------------ the script itself fails closed

    public static TheoryData<string, string, string?, string> UnsafeStartingStates => new()
    {
        // name, setup (superuser, in a copy of the template), cluster-wide cleanup, expected refusal text
        { "a table-level grant", "GRANT SELECT ON platform.settings TO lp_worker", null, "platform.settings: lp_worker has SELECT (table level)" },
        { "an extra column", "GRANT SELECT (security_stamp) ON identity.users TO lp_worker", null, "identity.users.security_stamp: lp_worker has SELECT" },
        { "the password hash column", "GRANT SELECT (password_hash) ON identity.users TO lp_worker", null, "identity.users.password_hash: lp_worker has SELECT" },
        { "a grant option", "GRANT SELECT (key) ON platform.settings TO lp_worker WITH GRANT OPTION", null, "platform.settings.key: lp_worker has SELECT WITH GRANT OPTION" },
        { "academic access", "GRANT USAGE ON SCHEMA academic TO lp_worker", null, "schema academic: lp_worker has USAGE" },
        { "create on a schema", "GRANT CREATE ON SCHEMA notification TO lp_worker", null, "schema notification: lp_worker has CREATE" },
        { "a PUBLIC table privilege", "GRANT SELECT ON identity.users TO PUBLIC", null, "identity.users: PUBLIC has SELECT (table level)" },
        { "a PUBLIC column privilege", "GRANT SELECT (email) ON identity.users TO PUBLIC", null, "identity.users.email: PUBLIC has SELECT" },
        { "PUBLIC create on schema public", "GRANT CREATE ON SCHEMA public TO PUBLIC", null, "schema public: PUBLIC has CREATE" },
        { "create on the database", "GRANT CREATE ON DATABASE {db} TO lp_worker", null, "lp_worker has CREATE" },
        { "a default privilege", "ALTER DEFAULT PRIVILEGES FOR ROLE lp_schema_owner IN SCHEMA platform GRANT SELECT ON TABLES TO lp_worker", null, "default privileges of lp_schema_owner in platform" },
        { "a function privilege", "GRANT EXECUTE ON FUNCTION content.reject_change() TO lp_worker", null, "lp_worker has EXECUTE" },
        { "a security definer function", "CREATE FUNCTION platform.g16_probe() RETURNS int LANGUAGE sql SECURITY DEFINER AS 'SELECT 1'", null, "platform.g16_probe() is SECURITY DEFINER" },
        { "an unapproved definer function in content", "CREATE FUNCTION content.ob61_probe() RETURNS int LANGUAGE sql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS 'SELECT 1'", null, "content.ob61_probe() is SECURITY DEFINER and not approved" },
        { "PUBLIC EXECUTE on an approved definer function", "GRANT EXECUTE ON FUNCTION content.claim_asset_objects(integer) TO PUBLIC", null, "approved function content.claim_asset_objects(integer): PUBLIC has EXECUTE" },
        { "a weakened search_path", "ALTER FUNCTION content.reserve_asset_object(text, interval) SET search_path = content, pg_temp", null, "approved function content.reserve_asset_object(text,interval) is not SECURITY DEFINER, not owned by lp_schema_owner or not hardened" },
        { "an approved function made invoker", "ALTER FUNCTION content.complete_asset_object_purge(text, uuid) SECURITY INVOKER", null, "approved function content.complete_asset_object_purge(text,uuid) is not SECURITY DEFINER" },
        { "an approved function of another owner", "ALTER FUNCTION content.quarantine_asset_object(text) OWNER TO lp_migrator", null, "approved function content.quarantine_asset_object(text) is not SECURITY DEFINER, not owned by lp_schema_owner" },
        { "an approved function missing", "DROP TRIGGER trg_version_assets_track_object_delete ON content.version_assets; DROP FUNCTION content.version_assets_release_object()", null, "approved function content.version_assets_release_object() is missing" },
        { "the tracking table", "GRANT SELECT ON content.asset_objects TO lp_worker", null, "content.asset_objects: lp_worker has SELECT (table level)" },
        { "the status check table", "GRANT SELECT ON content.video_status_checks TO lp_worker", null, "content.video_status_checks: lp_worker has SELECT (table level)" },
        { "the API's status function for lp_worker", "GRANT EXECUTE ON FUNCTION content.record_video_status(uuid, text, text, timestamptz, bigint, integer, text, timestamptz) TO lp_worker", null, "function content.record_video_status(uuid,text,text,timestamp with time zone,bigint,integer,text,timestamp with time zone): lp_worker has EXECUTE" },
        { "an API function for lp_worker", "GRANT EXECUTE ON FUNCTION content.reserve_asset_object(text, interval) TO lp_worker", null, "function content.reserve_asset_object(text,interval): lp_worker has EXECUTE" },
        { "an object owned by lp_worker", "CREATE TABLE platform.g16_owned (id int); ALTER TABLE platform.g16_owned OWNER TO lp_worker", null, "lp_worker owns relation platform.g16_owned" },
        { "a table of another owner", "ALTER TABLE platform.settings OWNER TO lp_api", null, "table platform.settings is owned by lp_api, not lp_schema_owner" },
        { "a schema of another owner", "ALTER SCHEMA identity OWNER TO lp_api", null, "schema identity is owned by lp_api, not lp_schema_owner" },
        { "a missing column", "ALTER TABLE platform.settings RENAME COLUMN value TO value_old", null, "column platform.settings.value is missing" },
        { "a predefined role membership", "GRANT pg_read_all_data TO lp_worker", "REVOKE pg_read_all_data FROM lp_worker", "membership: lp_worker is a member of pg_read_all_data" },
        { "a privileged attribute", "ALTER ROLE lp_worker CREATEDB", "ALTER ROLE lp_worker NOCREATEDB", "role lp_worker has a privileged attribute" },
    };

    [Theory]
    [MemberData(nameof(UnsafeStartingStates))]
    public async Task TheProposedScript_RefusesAnUnsafeStartingState_AndChangesNothing(string name, string setup, string? cleanup, string refusal)
    {
        var database = CopyOfTemplate();
        var copy = new TestDatabase(HangfireScripts.ForDatabase(factory.PostgresConnectionString, database));
        try
        {
            copy.Execute(setup.Replace("{db}", database, StringComparison.Ordinal));
            var before = copy.Column(LpWorkerAclSnapshot);

            var run = await HangfireScripts.RunAsync(factory.PostgresContainer, database, factory.Superuser, HangfireScripts.ProposedWorkerGrants);

            Assert.True(run.ExitCode != 0, $"{name}: the script did not refuse");
            Assert.Contains("nothing was changed", run.Stderr, StringComparison.Ordinal);
            Assert.Contains(refusal, run.Stderr, StringComparison.Ordinal);
            Assert.Equal(before, copy.Column(LpWorkerAclSnapshot));
        }
        finally
        {
            if (cleanup is not null)
            {
                _db.Execute(cleanup);
            }

            DropDatabase(database);
        }
    }

    [Fact]
    public async Task TheProposedScript_RefusesTheSupersededNonFinalTestGrants()
    {
        var database = CopyOfTemplate();
        try
        {
            var nonFinal = await HangfireScripts.RunAsync(factory.PostgresContainer, database, factory.Superuser, HangfireScripts.TestOnlyWorkerGrants);
            Assert.True(nonFinal.ExitCode == 0, nonFinal.Stderr);

            var run = await HangfireScripts.RunAsync(factory.PostgresContainer, database, factory.Superuser, HangfireScripts.ProposedWorkerGrants);

            Assert.True(run.ExitCode != 0);
            Assert.Contains("identity.users: lp_worker has SELECT (table level)", run.Stderr, StringComparison.Ordinal);
            Assert.Contains("notification.outbox_messages: lp_worker has UPDATE (table level)", run.Stderr, StringComparison.Ordinal);
            Assert.Equal("0", new TestDatabase(HangfireScripts.ForDatabase(factory.PostgresConnectionString, database)).Single(
                "SELECT count(*) FROM pg_attribute a CROSS JOIN LATERAL aclexplode(a.attacl) x WHERE x.grantee = 'lp_worker'::regrole"));
        }
        finally
        {
            DropDatabase(database);
        }
    }

    [Fact]
    public async Task TheProposedScript_RefusesANonSuperuser()
    {
        var database = CopyOfTemplate();
        try
        {
            var run = await HangfireScripts.RunAsync(factory.PostgresContainer, database, "lp_migrator", HangfireScripts.ProposedWorkerGrants);

            Assert.True(run.ExitCode != 0);
            Assert.Contains("run this script as a superuser", run.Stderr, StringComparison.Ordinal);
            Assert.DoesNotContain(
                new TestDatabase(HangfireScripts.ForDatabase(factory.PostgresConnectionString, database)).Column(LpWorkerAclSnapshot),
                entry => !entry.StartsWith("schema hangfire", StringComparison.Ordinal) && !entry.StartsWith("rel hangfire.", StringComparison.Ordinal)
                         && !entry.StartsWith("default ", StringComparison.Ordinal)); // nothing outside hangfire
        }
        finally
        {
            DropDatabase(database);
        }
    }

    [Fact]
    public async Task TheProposedScript_OnTheModelState_GrantsExactlyTheInventory_AndASecondRunChangesNothing()
    {
        var database = CopyOfTemplate();
        var copy = new TestDatabase(HangfireScripts.ForDatabase(factory.PostgresConnectionString, database));
        try
        {
            var hangfireBefore = copy.Column(LpWorkerAclSnapshot);
            Assert.Empty(copy.Column(LpWorkerColumnPrivileges));

            var first = await HangfireScripts.RunAsync(factory.PostgresContainer, database, factory.Superuser, HangfireScripts.ProposedWorkerGrants);
            Assert.True(first.ExitCode == 0, first.Stderr);
            var afterFirst = copy.Column(LpWorkerAclSnapshot);
            var second = await HangfireScripts.RunAsync(factory.PostgresContainer, database, factory.Superuser, HangfireScripts.ProposedWorkerGrants);
            Assert.True(second.ExitCode == 0, second.Stderr);

            Assert.Equal(afterFirst, copy.Column(LpWorkerAclSnapshot));
            Assert.Equal(ExpectedColumnPrivileges.Order(StringComparer.Ordinal), copy.Column(LpWorkerColumnPrivileges).Order(StringComparer.Ordinal));

            // Only additions outside hangfire: the Hangfire privileges are exactly as before.
            Assert.Equal(
                hangfireBefore.Where(IsHangfireEntry).ToList(),
                afterFirst.Where(IsHangfireEntry).ToList());
            Assert.Equal(
                ["db CONNECT", .. WorkerFunctionPrivileges.Select(function => $"fn {function}"), "schema content USAGE", "schema identity USAGE",
                 "schema notification USAGE", "schema platform USAGE"],
                afterFirst.Where(entry => !IsHangfireEntry(entry) && !entry.StartsWith("col ", StringComparison.Ordinal)).ToList());
        }
        finally
        {
            DropDatabase(database);
        }

        static bool IsHangfireEntry(string entry) =>
            entry.StartsWith("schema hangfire ", StringComparison.Ordinal) || entry.StartsWith("rel hangfire.", StringComparison.Ordinal)
            || entry.StartsWith("default ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheProposedScript_IgnoresAHostileSessionSearchPath_AndStillGrantsExactlyTheInventory()
    {
        const string pinned = "SET LOCAL search_path = pg_catalog;";
        const string hijacked = "hostile search_path reached";
        var script = await File.ReadAllTextAsync(HangfireScripts.ProposedWorkerGrants);
        Assert.Contains("BEGIN;", script, StringComparison.Ordinal);
        Assert.True(
            script.IndexOf(pinned, StringComparison.Ordinal) > script.IndexOf("BEGIN;", StringComparison.Ordinal)
            && script.IndexOf(pinned, StringComparison.Ordinal) < script.IndexOf("DO $environment$", StringComparison.Ordinal),
            "the script pins search_path right after BEGIN, before its first statement");

        var database = CopyOfTemplate();
        // No pooling: every check below is a new session, so it sees (or no longer sees) the database's search_path.
        var copy = new TestDatabase(new NpgsqlConnectionStringBuilder(HangfireScripts.ForDatabase(factory.PostgresConnectionString, database))
        {
            Pooling = false,
        }.ConnectionString);
        var unpinned = Path.Combine(Path.GetTempPath(), $"g16-unpinned-{Guid.NewGuid():N}.sql");
        var probe = Path.Combine(Path.GetTempPath(), $"g16-probe-{Guid.NewGuid():N}.sql");
        try
        {
            var before = copy.Column(LpWorkerAclSnapshot);

            // A hostile schema ahead of pg_catalog shadows two built-ins the script calls unqualified, with exactly
            // pg_catalog's signatures, and becomes the default search_path of every new session in this database.
            copy.Execute($"""
                CREATE SCHEMA hostile;
                CREATE FUNCTION hostile.current_setting(text) RETURNS text LANGUAGE plpgsql
                    AS $f$ BEGIN RAISE EXCEPTION '{hijacked}: current_setting'; END $f$;
                CREATE FUNCTION hostile.current_database() RETURNS name LANGUAGE plpgsql
                    AS $f$ BEGIN RAISE EXCEPTION '{hijacked}: current_database'; END $f$;
                ALTER DATABASE {database} SET search_path = hostile, pg_catalog, public;
                """);

            // Control: the trap works in a plain session.
            await File.WriteAllTextAsync(probe, "SELECT current_database();\n");
            var control = await HangfireScripts.RunAsync(factory.PostgresContainer, database, factory.Superuser, probe);
            Assert.True(control.ExitCode != 0, "the hostile search_path is not in effect");
            Assert.Contains(hijacked, control.Stderr, StringComparison.Ordinal);

            // Without the pinned search_path the script would call the hostile functions (and changes nothing).
            await File.WriteAllTextAsync(unpinned, script.Replace(pinned, "-- (removed for the test)", StringComparison.Ordinal));
            var unprotected = await HangfireScripts.RunAsync(factory.PostgresContainer, database, factory.Superuser, unpinned);
            Assert.True(unprotected.ExitCode != 0, "the unpinned copy was not redirected");
            Assert.Contains(hijacked, unprotected.Stderr, StringComparison.Ordinal);

            // The real script ignores the hostile path and completes.
            var run = await HangfireScripts.RunAsync(factory.PostgresContainer, database, factory.Superuser, HangfireScripts.ProposedWorkerGrants);
            Assert.True(run.ExitCode == 0, run.Stderr);
            Assert.DoesNotContain(hijacked, run.Stderr, StringComparison.Ordinal);

            // SET LOCAL ended with the transaction; with the database default removed, inspect the result normally.
            copy.Execute($"ALTER DATABASE {database} RESET search_path");
            Assert.Equal(ExpectedColumnPrivileges.Order(StringComparer.Ordinal), copy.Column(LpWorkerColumnPrivileges).Order(StringComparer.Ordinal));
            var after = copy.Column(LpWorkerAclSnapshot);
            Assert.Equal(
                ["db CONNECT", .. WorkerFunctionPrivileges.Select(function => $"fn {function}"), "schema content USAGE", "schema identity USAGE",
                 "schema notification USAGE", "schema platform USAGE"],
                after.Except(before).Where(entry => !entry.StartsWith("col ", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList());
            Assert.Empty(before.Except(after)); // nothing removed
            Assert.Equal("false", copy.Single("SELECT has_schema_privilege('lp_worker', 'hostile', 'USAGE')::text"));
        }
        finally
        {
            File.Delete(unpinned);
            File.Delete(probe);
            DropDatabase(database);
        }
    }

    // ------------------------------------------------------------------ helpers

    private sealed record Seed(Guid UserId, string Email, Guid MessageId, string Token);

    private sealed record OutboxRow(string Status, string Attempts, string Payload, string Rest);

    /// <summary>The Worker's database operations, by name (see <see cref="RunEveryWorkerOperationAsync"/>).</summary>
    private static readonly string[] WorkerOperations =
    [
        "localization refresh", "key ring read", "token check and recipient lookup", "outbox backlog", "outbox expiry sweep",
        "outbox attempt limit", "outbox claim", "outbox mark sent", "outbox close", "outbox dead letter",
        "outbox release with retry time", "outbox release", "asset object consistency check", "asset object claim",
        "asset object complete delete", "asset object complete purge", "asset object failure record", "video status claim",
        "video status record",
    ];

    /// <summary>
    /// Runs every database operation the Worker performs outside Hangfire, each in its own scope of a fresh Worker host
    /// connected as lp_worker. The outbox statements use the cycle's exclusion list and an unknown claim, so they check
    /// every privilege (PostgreSQL checks them before reading any row) without changing the seeded message. Returns the
    /// SQLSTATE (or exception type) per operation, null on success.
    /// </summary>
    private async Task<Dictionary<string, string?>> RunEveryWorkerOperationAsync(Seed seed)
    {
        var results = new Dictionary<string, string?>();
        var logs = new CapturingLogs();
        using var host = BuildWorker(logs: logs);
        var now = DateTimeOffset.UtcNow;
        var unknown = new OutboxClaim(Guid.NewGuid(), Guid.NewGuid());

        async Task Run(string name, Func<IServiceProvider, Task> operation)
        {
            await using var scope = host.Services.CreateAsyncScope();
            try
            {
                await operation(scope.ServiceProvider);
                results[name] = null;
            }
            catch (Exception exception)
            {
                results[name] = SqlStateOf(exception) ?? exception.GetType().Name;
            }
        }

        Task Outbox<T>(string name, Func<IOutboxDispatchRepository, CancellationToken, Task<T>> statement) => Run(name, services =>
            services.GetRequiredService<ITransactionRunner>().ExecuteAsync(ct => statement(services.GetRequiredService<IOutboxDispatchRepository>(), ct)));

        await Run("localization refresh", async services =>
        {
            if (!await services.GetRequiredService<LocalizationSettingsStore>().RefreshAsync())
            {
                // The Worker's refresh logs only a sanitized summary with the SQLSTATE.
                var summary = string.Join("\n", logs.Entries.Where(entry => entry.Category == StoreCategory).Select(entry => entry.Text));
                var state = Regex.Match(summary, @"SQLSTATE (\w{5})", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
                throw new LocalizationRefreshFailed(state.Success ? state.Groups[1].Value : null);
            }
        });
        await Run("key ring read", services =>
        {
            _ = services.GetRequiredService<IKeyManager>().GetAllKeys();
            return Task.CompletedTask;
        });
        await Run("token check and recipient lookup", async services =>
        {
            var recipient = await services.GetRequiredService<IAccountTokenDispatchCheck>()
                .FindRecipientAsync(seed.UserId, AccountTokenPurpose.PasswordReset, seed.Token);
            if (recipient?.Email != seed.Email)
            {
                throw new InvalidOperationException("The recipient was not found.");
            }
        });
        await Outbox("outbox backlog", (repository, ct) => repository.ReadBacklogAsync(now, ct));
        await Outbox("outbox expiry sweep", (repository, ct) => repository.ExpireDueAsync(now, 10, ct));
        await Outbox("outbox attempt limit", (repository, ct) => repository.DeadLetterExhaustedAsync(OutboxDispatchSettings.MaxAttempts, now, 10, ct));
        await Outbox("outbox claim", async (repository, ct) =>
        {
            var excluded = _db.Column("SELECT id::text FROM notification.outbox_messages").Select(Guid.Parse).ToList();
            return await repository.ClaimNextAsync(now, TimeSpan.FromMinutes(1), OutboxDispatchSettings.MaxAttempts, excluded, ct)
                   is null ? 0 : throw new InvalidOperationException("An excluded message was claimed.");
        });
        await Outbox("outbox mark sent", (repository, ct) => repository.MarkSentAsync(unknown, now, ct));
        await Outbox("outbox close", (repository, ct) => repository.CloseAsync(unknown, OutboxMessageStatus.Cancelled, now, ct));
        await Outbox("outbox dead letter", (repository, ct) => repository.DeadLetterAsync(unknown, true, now, ct));
        await Outbox("outbox release with retry time", (repository, ct) => repository.ReleaseAsync(unknown, true, now.AddMinutes(1), now, ct));
        await Outbox("outbox release", (repository, ct) => repository.ReleaseAsync(unknown, true, null, now, ct));

        // OB-61: the cleanup's function calls (nothing is due and the claim is unknown, so nothing changes).
        var unknownObject = new ClaimedAssetObject("content-assets/" + Guid.NewGuid().ToString("N"), Guid.NewGuid(), false);
        Task Objects<T>(string name, Func<IAssetObjectCleanupStore, Task<T>> call) =>
            Run(name, services => call(services.GetRequiredService<IAssetObjectCleanupStore>()));
        await Objects("asset object consistency check", store => store.QuarantineInconsistentAsync());
        await Objects("asset object claim", store => store.ClaimAsync(AssetObjectCleanupSettings.MaxClaim));
        await Objects("asset object complete delete", store => store.CompleteDeleteAsync(unknownObject));
        await Objects("asset object complete purge", store => store.CompletePurgeAsync(unknownObject));
        await Objects("asset object failure record", store => store.RecordFailureAsync(unknownObject, "timeout"));

        // L3.2a B2: the video status checks (nothing is due; the claim is unknown, so the record writes nothing).
        var unknownCheck = new ClaimedVideoCheck(Guid.NewGuid(), Guid.NewGuid(), "unknown", VideoStatus.AwaitingUpload, null);
        Task Checks<T>(string name, Func<IVideoStatusSyncStore, Task<T>> call) =>
            Run(name, services => call(services.GetRequiredService<IVideoStatusSyncStore>()));
        await Checks("video status claim", store => store.ClaimAsync(VideoStatusSyncSettings.MaxClaim));
        await Checks("video status record", async store =>
            await store.RecordAsync(new VideoCheckResult(unknownCheck, null, now, "g16probe", null)) == VideoCheckOutcome.LostClaim
                ? 0 : throw new InvalidOperationException("An unknown claim recorded a check."));
        return results;
    }

    private sealed class LocalizationRefreshFailed(string? sqlState) : Exception("The localization refresh failed.")
    {
        public string? SqlState { get; } = sqlState;
    }

    private static string? SqlStateOf(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            switch (current)
            {
                case PostgresException postgres:
                    return postgres.SqlState;
                case LocalizationRefreshFailed refresh:
                    return refresh.SqlState;
                case AggregateException aggregate when aggregate.InnerExceptions.Count > 0:
                    return aggregate.InnerExceptions.Select(SqlStateOf).FirstOrDefault(state => state is not null);
            }
        }

        return null;
    }

    private IHost BuildWorker(IEmailSender? emails = null, CapturingLogs? logs = null) => TestWorkerHost.Build(
        "Production",
        new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = factory.WorkerConnectionString,
            ["ConnectionStrings:Redis"] = factory.RedisConnectionString,
        },
        services =>
        {
            if (emails is not null)
            {
                services.AddSingleton(emails);
            }
        },
        logs);

    private static async Task<OutboxDispatchCycleResult> DispatchAsync(IHost host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<DispatchDueMessagesHandler>().DispatchAsync();
    }

    private static Task<HealthReport> ReadinessAsync(IHost host) => host.Services.GetRequiredService<HealthCheckService>()
        .CheckHealthAsync(registration => registration.Tags.Contains(LearningPlatform.Infrastructure.DependencyInjection.ReadyHealthCheckTag));

    private static async Task<T> OutboxAsync<T>(IHost host, Func<IOutboxDispatchRepository, CancellationToken, Task<T>> statement)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IOutboxDispatchRepository>();
        return await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(ct => statement(repository, ct));
    }

    private static async Task<OutboxClaim> ClaimAsync(IHost host, DateTimeOffset now)
    {
        var claimed = await OutboxAsync(host, (repository, ct) => repository.ClaimNextAsync(now, TimeSpan.FromMinutes(1), OutboxDispatchSettings.MaxAttempts, [], ct));
        Assert.NotNull(claimed);
        return claimed.Claim;
    }

    private string Message(Guid id, string expression) => _db.Single($"SELECT {expression} FROM notification.outbox_messages WHERE id = '{id}'");

    private OutboxRow MessageState(Guid id)
    {
        var row = Assert.Single(_db.Rows($"""
            SELECT status, attempts::text, coalesce(encode(protected_payload, 'hex'), ''),
                   concat_ws('|', claim_id, lease_until, next_attempt_at, status_changed_at, expires_at, kind, recipient_user_id)
              FROM notification.outbox_messages WHERE id = '{id}'
            """));
        return new OutboxRow(row[0], row[1], row[2], row[3]);
    }

    private void ResetOutbox() => _db.Execute("DELETE FROM notification.outbox_messages");

    /// <summary>The shadow property's name (ApplicationUserConfiguration.HasPasswordProperty is internal to Infrastructure).</summary>
    private const string ApplicationUserConfigurationHasPassword = "HasPassword";

    private static NewUserAccount NewAccount(bool emailConfirmed) =>
        new($"g16-{Guid.NewGuid():N}@example.com", "Has Password Probe", SystemRoles.AcademicAdminId, null, emailConfirmed);

    private async Task<T> AccountsAsync<T>(Func<IUserAccountService, CancellationToken, Task<T>> operation)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IUserAccountService>();
        return await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(ct => operation(accounts, ct));
    }

    private string HasPassword(Guid userId) => _db.Single($"SELECT has_password::text FROM identity.users WHERE id = '{userId}'");

    private string PasswordHash(Guid userId) => _db.Single($"SELECT coalesce(password_hash, '') FROM identity.users WHERE id = '{userId}'");

    private async Task<string> IssueAsync(Guid userId, AccountTokenPurpose purpose)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        return await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async ct => (await tokens.IssueAsync(userId, purpose, ct)).Value);
    }

    /// <summary>The Worker's dispatch-time check, as lp_worker: the recipient's email, or null when not eligible.</summary>
    private async Task<string?> RecipientAsync(Guid userId, AccountTokenPurpose purpose, string token)
    {
        using var host = BuildWorker();
        await using var scope = host.Services.CreateAsyncScope();
        var recipient = await scope.ServiceProvider.GetRequiredService<IAccountTokenDispatchCheck>().FindRecipientAsync(userId, purpose, token);
        return recipient?.Email;
    }

    private static string? RolledBack(string connectionString, string sql)
    {
        using var connection = new NpgsqlConnection(connectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction();
        try
        {
            using var command = new NpgsqlCommand(sql, connection, transaction);
            command.ExecuteNonQuery();
            return null;
        }
        catch (PostgresException exception)
        {
            return exception.SqlState;
        }
    }

    private async Task<Seed> SeedAsync()
    {
        var account = await TestAccounts.CreateAsync(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        var outbox = scope.ServiceProvider.GetRequiredService<INotificationOutbox>();
        var token = await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async ct =>
        {
            var issued = await tokens.IssueAsync(account.Id, AccountTokenPurpose.PasswordReset, ct);
            await outbox.EnqueueAccountTokenEmailAsync(new AccountTokenEmail(OutboxMessageKind.PasswordReset, account.Id, issued.Value, issued.ExpiresAt), ct);
            return issued.Value;
        });
        var id = Guid.Parse(_db.Single(
            $"SELECT id::text FROM notification.outbox_messages WHERE recipient_user_id = '{account.Id}' AND status = 'Pending'"));
        return new Seed(account.Id, account.Email, id, token);
    }

    /// <summary>Runs <paramref name="sql"/> as lp_worker inside a transaction that is rolled back; the SQLSTATE, or null.</summary>
    private string? AsWorkerRolledBack(string sql, bool commit = false)
    {
        using var connection = new NpgsqlConnection(factory.WorkerConnectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction();
        try
        {
            using var command = new NpgsqlCommand(sql, connection, transaction);
            command.ExecuteNonQuery();
            if (commit)
            {
                transaction.Commit();
            }

            return null;
        }
        catch (PostgresException exception)
        {
            return exception.SqlState;
        }
    }

    private string CopyOfTemplate()
    {
        var name = "g16_" + Guid.NewGuid().ToString("N")[..12];
        _db.Execute($"CREATE DATABASE {name} TEMPLATE {WorkerGrantsApiFactory.Template}");
        return name;
    }

    private void DropDatabase(string name) => _db.Execute($"DROP DATABASE IF EXISTS {name} WITH (FORCE)");
}

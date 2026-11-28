using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Persistence;

/// <summary>Own container: one test migrates this database down and up again.</summary>
public sealed class ClassAccessSchemaApiFactory : ContainersApiFactory;

/// <summary>
/// S4.1b (migration M4b <c>Identity_ClassAccess</c>): the alternate key <c>users (id, role_id)</c>,
/// <c>identity.user_class_access</c> (S4-D7), <c>identity.student_class_access</c> (OB-1), the primary class (OB-4) and
/// the SuperAdmin-only permission <c>users.manage-class-access</c> (S4-D2, OB-59). Every critical rule is checked
/// through direct SQL, so the database itself holds it. Against a DISPOSABLE database only.
/// </summary>
public sealed class ClassAccessSchemaTests(ClassAccessSchemaApiFactory factory) : IClassFixture<ClassAccessSchemaApiFactory>
{
    private const string DeclaredClassMigration = "20261119111027_Identity_StudentDeclaredClass";
    private const string ClassAccessMigration = "20261119114059_Identity_ClassAccess";
    private const string PrimaryClassKey = "fk_student_profiles_student_class_access_primary_class";
    private const string ManageClassAccessId = "00000000-0000-7000-8000-000000000111";

    /// <summary>PostgreSQL SQLSTATE <c>generated_always</c> (no named constant in Npgsql).</summary>
    private const string GeneratedAlways = "428C9";

    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class7 = AcademicReferenceData.ClassId(7);
    private static readonly Guid Class8 = AcademicReferenceData.ClassId(8);
    private static readonly DateTimeOffset At = new(2026, 11, 19, 8, 0, 0, TimeSpan.Zero);

    private TestDatabase Db => new(factory.PostgresConnectionString);

    // ---------------------------------------------------------------- schema

    [Fact]
    public void Schema_UsersAlternateKey_AndBothTables_HaveTheDocumentedConstraints()
    {
        Assert.Equal(["u|id,role_id"], Db.Column(
            "SELECT c.contype::text || '|' || string_agg(a.attname, ',' ORDER BY array_position(c.conkey, a.attnum)) FROM pg_constraint c " +
            "JOIN pg_attribute a ON a.attrelid = c.conrelid AND a.attnum = ANY (c.conkey) WHERE c.conname = 'ux_users_id_role_id' GROUP BY c.contype, c.conkey"));

        Assert.Equal(
            [
                "ck_user_class_access_role_id|c", "fk_user_class_access_classes_class_id|f|r|academic.classes",
                "fk_user_class_access_users_granted_by|f|r|identity.users", "fk_user_class_access_users_user_id_role_id|f|r|identity.users",
                "pk_user_class_access|p",
            ],
            ConstraintsOf("user_class_access"));
        Assert.Equal(
            [
                "ck_student_class_access_revocation|c", "ck_student_class_access_status|c",
                "fk_student_class_access_classes_class_id|f|r|academic.classes", "fk_student_class_access_users_approved_by|f|r|identity.users",
                "fk_student_class_access_users_revoked_by|f|r|identity.users",
                "fk_student_class_access_users_student_user_id_role_id|f|r|identity.users", "pk_student_class_access|p",
            ],
            ConstraintsOf("student_class_access"));

        Assert.Contains("ix_user_class_access_class_id", IndexesOf("user_class_access"));
        Assert.Contains("ix_student_class_access_class_id", IndexesOf("student_class_access"));
        Assert.Contains("ux_student_class_access_student_user_id_class_id_status", IndexesOf("student_class_access"));

        // The primary-class key: deferred, NO ACTION, to (student_user_id, class_id, status).
        Assert.Equal(["true|true|a|a|identity.student_class_access"], Db.Column(
            "SELECT condeferrable::text || '|' || condeferred::text || '|' || confupdtype::text || '|' || confdeltype::text || '|' || confrelid::regclass::text " +
            $"FROM pg_constraint WHERE conname = '{PrimaryClassKey}'"));
        Assert.Equal(["Approved|ALWAYS"], Db.Column(
            "SELECT generation_expression || '|' || is_generated FROM information_schema.columns " +
            "WHERE table_schema = 'identity' AND table_name = 'student_profiles' AND column_name = 'primary_class_access_status'")
            .Select(value => value.Replace("'", string.Empty, StringComparison.Ordinal).Replace("::character varying", string.Empty, StringComparison.Ordinal)));
    }

    [Fact]
    public void Permission_ManageClassAccess_IsSeededSuperAdminOnly_WithoutEligibility_AndCannotBeGranted()
    {
        Assert.Equal(["users.manage-class-access|users|false|Grant and revoke class access."], Db.Column(
            $"SELECT code || '|' || \"group\" || '|' || is_delegable::text || '|' || description FROM identity.permissions WHERE id = '{ManageClassAccessId}'"));
        Assert.Equal("0", Db.Single($"SELECT count(*) FROM identity.permission_role_eligibility WHERE permission_id = '{ManageClassAccessId}'"));
        Assert.Equal(Permissions.Catalog.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), Db.Single("SELECT count(*) FROM identity.permissions"));

        // OB-59 in the database: no role can be granted it.
        foreach (var role in new[] { SystemRoles.AcademicAdminId, SystemRoles.MarketingId })
        {
            var refused = Assert.Throws<PostgresException>(() =>
                Db.Execute($"INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{role}', '{ManageClassAccessId}')"));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
        }

        foreach (var role in new[] { SystemRoles.StudentId, SystemRoles.SuperAdminId })
        {
            var refused = Assert.Throws<PostgresException>(() =>
                Db.Execute($"INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{role}', '{ManageClassAccessId}')"));
            Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        }

        Assert.Equal("0", Db.Single($"SELECT count(*) FROM identity.role_permissions WHERE permission_id = '{ManageClassAccessId}'"));
    }

    // ---------------------------------------------------------------- user_class_access (S4-D7)

    [Theory]
    [InlineData("AcademicAdmin")]
    [InlineData("Marketing")]
    public async Task UserClassAccess_ForAcademicAdminOrMarketing_IsStored(string role)
    {
        var roleId = RoleId(role);
        var user = await NewUserAsync(roleId);
        var superAdmin = await NewUserAsync(SystemRoles.SuperAdminId);

        await SaveAsync(db => db.Set<UserClassAccess>().Add(new UserClassAccess(user, roleId, Class6, superAdmin, At)));

        Assert.Equal($"{roleId}|{Class6}|{superAdmin}", Db.Single(
            $"SELECT role_id || '|' || class_id || '|' || granted_by FROM identity.user_class_access WHERE user_id = '{user}'"));
    }

    [Theory]
    [InlineData("SuperAdmin")]
    [InlineData("Student")]
    public async Task UserClassAccess_DirectSql_ForSuperAdminOrStudent_IsRefusedByTheCheck(string role)
    {
        var roleId = RoleId(role);
        var user = await NewUserAsync(roleId);
        var superAdmin = await NewUserAsync(SystemRoles.SuperAdminId);

        var refused = Assert.Throws<PostgresException>(() => InsertUserClassAccess(user, roleId, Class6, superAdmin));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Equal("ck_user_class_access_role_id", refused.ConstraintName);
    }

    [Fact]
    public async Task UserClassAccess_DirectSql_WithARoleThatIsNotTheAccountsRole_IsRefusedByTheCompositeKey()
    {
        var marketing = await NewUserAsync(SystemRoles.MarketingId);
        var student = await NewUserAsync(SystemRoles.StudentId);
        var superAdmin = await NewUserAsync(SystemRoles.SuperAdminId);

        foreach (var user in new[] { marketing, student, Guid.NewGuid() })
        {
            var refused = Assert.Throws<PostgresException>(() => InsertUserClassAccess(user, SystemRoles.AcademicAdminId, Class6, superAdmin));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
            Assert.Equal("fk_user_class_access_users_user_id_role_id", refused.ConstraintName);
        }
    }

    [Fact]
    public async Task UserClassAccess_DirectSql_DuplicateUnknownClassOrUnknownGranter_IsRefused()
    {
        var admin = await NewUserAsync(SystemRoles.AcademicAdminId);
        var superAdmin = await NewUserAsync(SystemRoles.SuperAdminId);
        InsertUserClassAccess(admin, SystemRoles.AcademicAdminId, Class6, superAdmin);

        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.Throws<PostgresException>(() => InsertUserClassAccess(admin, SystemRoles.AcademicAdminId, Class6, superAdmin)).SqlState);
        Assert.Equal("fk_user_class_access_classes_class_id", Assert.Throws<PostgresException>(() => InsertUserClassAccess(admin, SystemRoles.AcademicAdminId, Guid.NewGuid(), superAdmin)).ConstraintName);
        Assert.Equal("fk_user_class_access_users_granted_by", Assert.Throws<PostgresException>(() => InsertUserClassAccess(admin, SystemRoles.AcademicAdminId, Class7, Guid.NewGuid())).ConstraintName);
        Assert.Equal("1", Db.Single($"SELECT count(*) FROM identity.user_class_access WHERE user_id = '{admin}'"));
    }

    [Fact]
    public async Task UserClassAccess_TheRoleOfAnAssignedAccount_CannotChange_UntilTheAssignmentIsRemoved()
    {
        var admin = await NewUserAsync(SystemRoles.AcademicAdminId);
        var superAdmin = await NewUserAsync(SystemRoles.SuperAdminId);
        InsertUserClassAccess(admin, SystemRoles.AcademicAdminId, Class6, superAdmin);

        var refused = Assert.Throws<PostgresException>(() => Db.Execute($"UPDATE identity.users SET role_id = '{SystemRoles.StudentId}' WHERE id = '{admin}'"));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
        Assert.Equal(SystemRoles.AcademicAdminId.ToString(), Db.Single($"SELECT role_id FROM identity.users WHERE id = '{admin}'"));

        Db.Execute($"DELETE FROM identity.user_class_access WHERE user_id = '{admin}'");
        Db.Execute($"UPDATE identity.users SET role_id = '{SystemRoles.MarketingId}' WHERE id = '{admin}'");
        Assert.Equal(SystemRoles.MarketingId.ToString(), Db.Single($"SELECT role_id FROM identity.users WHERE id = '{admin}'"));
    }

    // ---------------------------------------------------------------- student_class_access (OB-1)

    [Fact]
    public async Task StudentClassAccess_ForAStudentWithoutAProfile_IsStored_WithTheGeneratedStudentRole()
    {
        var student = await NewUserAsync(SystemRoles.StudentId);
        var superAdmin = await NewUserAsync(SystemRoles.SuperAdminId);

        await SaveAsync(db => db.Set<StudentClassAccess>().Add(new StudentClassAccess(student, Class6, superAdmin, At)));

        Assert.Equal($"Approved|{SystemRoles.StudentId}|<null>|<null>", string.Join("|", Db.Rows(
            $"SELECT status, role_id, revoked_by, revoked_at FROM identity.student_class_access WHERE student_user_id = '{student}'").Single()));
        Assert.Equal("0", Db.Single($"SELECT count(*) FROM identity.student_profiles WHERE user_id = '{student}'")); // no profile created
    }

    [Theory]
    [InlineData("SuperAdmin")]
    [InlineData("AcademicAdmin")]
    [InlineData("Marketing")]
    public async Task StudentClassAccess_DirectSql_ForAnyOtherRole_IsRefusedByTheCompositeKey(string role)
    {
        var user = await NewUserAsync(RoleId(role));
        var superAdmin = await NewUserAsync(SystemRoles.SuperAdminId);

        var refused = Assert.Throws<PostgresException>(() => InsertStudentClassAccess(user, Class6, superAdmin));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
        Assert.Equal("fk_student_class_access_users_student_user_id_role_id", refused.ConstraintName);
    }

    [Fact]
    public async Task StudentClassAccess_DirectSql_RoleIdCannotBeWritten()
    {
        var student = await NewUserAsync(SystemRoles.StudentId);
        var superAdmin = await NewUserAsync(SystemRoles.SuperAdminId);
        InsertStudentClassAccess(student, Class6, superAdmin);

        var insert = Assert.Throws<PostgresException>(() => Db.Execute(
            "INSERT INTO identity.student_class_access (student_user_id, class_id, status, approved_by, approved_at, role_id) " +
            $"VALUES ('{student}', '{Class7}', 'Approved', '{superAdmin}', now(), '{SystemRoles.AcademicAdminId}')"));
        var update = Assert.Throws<PostgresException>(() => Db.Execute(
            $"UPDATE identity.student_class_access SET role_id = '{SystemRoles.AcademicAdminId}' WHERE student_user_id = '{student}'"));

        Assert.Equal(GeneratedAlways, insert.SqlState);
        Assert.Equal(GeneratedAlways, update.SqlState);
    }

    [Fact]
    public async Task StudentClassAccess_DirectSql_DuplicateStatusAndRevocationRules_AreEnforced()
    {
        var student = await NewUserAsync(SystemRoles.StudentId);
        var superAdmin = await NewUserAsync(SystemRoles.SuperAdminId);
        InsertStudentClassAccess(student, Class6, superAdmin);

        // One row per Student and class, whatever the status.
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.Throws<PostgresException>(() => InsertStudentClassAccess(student, Class6, superAdmin)).SqlState);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.Throws<PostgresException>(() => Db.Execute(
            "INSERT INTO identity.student_class_access (student_user_id, class_id, status, approved_by, approved_at, revoked_by, revoked_at) " +
            $"VALUES ('{student}', '{Class6}', 'Revoked', '{superAdmin}', now() - interval '1 hour', '{superAdmin}', now())")).SqlState);

        string[] invalid =
        [
            "SET status = 'Pending'",
            $"SET revoked_at = now(), revoked_by = '{superAdmin}'", // Approved with revocation data
            "SET status = 'Revoked'", // Revoked without who and when
            $"SET status = 'Revoked', revoked_by = '{superAdmin}', revoked_at = approved_at - interval '1 second'", // before the approval
        ];
        foreach (var change in invalid)
        {
            var refused = Assert.Throws<PostgresException>(() => Db.Execute(
                $"UPDATE identity.student_class_access {change} WHERE student_user_id = '{student}' AND class_id = '{Class6}'"));
            Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        }

        Assert.Equal("Approved", Db.Single($"SELECT status FROM identity.student_class_access WHERE student_user_id = '{student}'"));
        Assert.Equal("fk_student_class_access_classes_class_id", Assert.Throws<PostgresException>(() => InsertStudentClassAccess(student, Guid.NewGuid(), superAdmin)).ConstraintName);
        Assert.Equal("fk_student_class_access_users_approved_by", Assert.Throws<PostgresException>(() => InsertStudentClassAccess(student, Class7, Guid.NewGuid())).ConstraintName);
    }

    [Fact]
    public async Task StudentClassAccess_RevokeAndApproveAgain_ReuseTheRow()
    {
        var student = await NewUserAsync(SystemRoles.StudentId);
        var superAdmin = await NewUserAsync(SystemRoles.SuperAdminId);
        await SaveAsync(db => db.Set<StudentClassAccess>().Add(new StudentClassAccess(student, Class6, superAdmin, At)));

        await ChangeAccessAsync(student, Class6, access => access.Revoke(superAdmin, At.AddHours(1), profile: null));
        Assert.Equal($"Revoked|{superAdmin}", Db.Single($"SELECT status || '|' || revoked_by FROM identity.student_class_access WHERE student_user_id = '{student}'"));

        await ChangeAccessAsync(student, Class6, access => access.Approve(superAdmin, At.AddHours(2)));
        Assert.Equal("Approved|<null>|1", string.Join("|", Db.Rows(
            "SELECT status, revoked_by, (SELECT count(*) FROM identity.student_class_access s WHERE s.student_user_id = a.student_user_id) " +
            $"FROM identity.student_class_access a WHERE student_user_id = '{student}'").Single()));
    }

    [Fact]
    public async Task Deletes_OfClassesOrUsersInUse_AreRestricted()
    {
        var admin = await NewUserAsync(SystemRoles.AcademicAdminId);
        var student = await NewUserAsync(SystemRoles.StudentId);
        var superAdmin = await NewUserAsync(SystemRoles.SuperAdminId);
        InsertUserClassAccess(admin, SystemRoles.AcademicAdminId, Class8, superAdmin);
        InsertStudentClassAccess(student, Class8, superAdmin);

        foreach (var sql in new[]
                 {
                     $"DELETE FROM academic.classes WHERE id = '{Class8}'",
                     $"DELETE FROM identity.users WHERE id = '{admin}'",
                     $"DELETE FROM identity.users WHERE id = '{student}'",
                     $"DELETE FROM identity.users WHERE id = '{superAdmin}'",
                 })
        {
            var refused = await InRolledBackTransactionAsync(sql);
            Assert.Equal(PostgresErrorCodes.RestrictViolation, refused.SqlState);
        }

        Assert.Equal("1|1", Db.Single(
            $"SELECT (SELECT count(*) FROM identity.user_class_access WHERE user_id = '{admin}') || '|' || (SELECT count(*) FROM identity.student_class_access WHERE student_user_id = '{student}')"));
    }

    // ---------------------------------------------------------------- primary class (OB-4)

    [Fact]
    public async Task PrimaryClass_AnApprovedOwnClass_IsStored_AndRevokingItThroughTheDomainClearsItAtomically()
    {
        var (student, superAdmin) = await StudentWithProfileAsync();
        await SaveAsync(db => db.Set<StudentClassAccess>().AddRange(
            new StudentClassAccess(student, Class6, superAdmin, At), new StudentClassAccess(student, Class7, superAdmin, At)));
        await ChangeProfileAndAccessAsync(student, Class6, (profile, access) => profile.SetPrimaryClass(access));
        Assert.Equal($"{Class6}|Approved", Db.Single($"SELECT primary_class_id || '|' || primary_class_access_status FROM identity.student_profiles WHERE user_id = '{student}'"));

        await ChangeProfileAndAccessAsync(student, Class6, (profile, access) => access.Revoke(superAdmin, At.AddHours(1), profile));

        Assert.Equal("<null>", Db.Single($"SELECT primary_class_id FROM identity.student_profiles WHERE user_id = '{student}'"));
        Assert.Equal("Revoked", Db.Single($"SELECT status FROM identity.student_class_access WHERE student_user_id = '{student}' AND class_id = '{Class6}'"));
    }

    [Fact]
    public async Task PrimaryClass_RevokedWithoutClearing_FailsAtCommit_AndNothingChanges()
    {
        var (student, superAdmin) = await StudentWithProfileAsync();
        InsertStudentClassAccess(student, Class6, superAdmin);
        Db.Execute($"UPDATE identity.student_profiles SET primary_class_id = '{Class6}' WHERE user_id = '{student}'");

        // Through EF, bypassing the domain rule (no profile passed): the deferred key refuses the commit. (The row was
        // approved by SQL at now() - 1 hour, so the revocation uses the current time.)
        var efFailure = await Assert.ThrowsAnyAsync<Exception>(() =>
            ChangeAccessAsync(student, Class6, access => access.Revoke(superAdmin, DateTimeOffset.UtcNow, profile: null)));
        Assert.Equal(PrimaryClassKey, FindPostgres(efFailure)?.ConstraintName);

        // Through direct SQL (one statement, autocommit).
        var sqlFailure = Assert.Throws<PostgresException>(() => Db.Execute(
            $"UPDATE identity.student_class_access SET status = 'Revoked', revoked_by = '{superAdmin}', revoked_at = now() WHERE student_user_id = '{student}'"));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, sqlFailure.SqlState);
        Assert.Equal(PrimaryClassKey, sqlFailure.ConstraintName);

        Assert.Equal($"{Class6}|Approved", Db.Single(
            "SELECT p.primary_class_id || '|' || a.status FROM identity.student_profiles p JOIN identity.student_class_access a " +
            $"ON a.student_user_id = p.user_id WHERE p.user_id = '{student}'"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PrimaryClass_RevokeAndClearInOneTransaction_SucceedsInEitherOrder(bool revokeFirst)
    {
        var (student, superAdmin) = await StudentWithProfileAsync();
        InsertStudentClassAccess(student, Class6, superAdmin);
        Db.Execute($"UPDATE identity.student_profiles SET primary_class_id = '{Class6}' WHERE user_id = '{student}'");
        var revoke = $"UPDATE identity.student_class_access SET status = 'Revoked', revoked_by = '{superAdmin}', revoked_at = now() WHERE student_user_id = '{student}'";
        var clear = $"UPDATE identity.student_profiles SET primary_class_id = NULL WHERE user_id = '{student}'";

        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using (var transaction = await connection.BeginTransactionAsync())
        {
            foreach (var sql in revokeFirst ? new[] { revoke, clear } : new[] { clear, revoke })
            {
                await using var command = new NpgsqlCommand(sql, connection, transaction);
                await command.ExecuteNonQueryAsync();
            }

            await transaction.CommitAsync();
        }

        Assert.Equal("<null>|Revoked", Db.Single(
            "SELECT coalesce(p.primary_class_id::text, '<null>') || '|' || a.status FROM identity.student_profiles p " +
            $"JOIN identity.student_class_access a ON a.student_user_id = p.user_id WHERE p.user_id = '{student}'"));
    }

    [Fact]
    public async Task PrimaryClass_DirectSql_NotApprovedAnotherStudentsOrWithoutAccess_IsRefused()
    {
        var (student, superAdmin) = await StudentWithProfileAsync();
        var other = await NewUserAsync(SystemRoles.StudentId);
        InsertStudentClassAccess(other, Class6, superAdmin); // another Student's approved class
        Db.Execute(
            "INSERT INTO identity.student_class_access (student_user_id, class_id, status, approved_by, approved_at, revoked_by, revoked_at) " +
            $"VALUES ('{student}', '{Class7}', 'Revoked', '{superAdmin}', now() - interval '1 hour', '{superAdmin}', now())");

        foreach (var classId in new[] { Class6, Class7, Class8, Guid.NewGuid() })
        {
            var refused = Assert.Throws<PostgresException>(() =>
                Db.Execute($"UPDATE identity.student_profiles SET primary_class_id = '{classId}' WHERE user_id = '{student}'"));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
            Assert.Equal(PrimaryClassKey, refused.ConstraintName);
        }

        var generated = Assert.Throws<PostgresException>(() =>
            Db.Execute($"UPDATE identity.student_profiles SET primary_class_access_status = 'Revoked' WHERE user_id = '{student}'"));
        Assert.Equal(GeneratedAlways, generated.SqlState);
        Assert.Equal("<null>", Db.Single($"SELECT primary_class_id FROM identity.student_profiles WHERE user_id = '{student}'"));
    }

    [Fact]
    public async Task PrimaryClass_ProfileCreatedLater_MayUseAnAlreadyApprovedClass_ButNotAnUnapprovedOne()
    {
        var student = await NewUserAsync(SystemRoles.StudentId);
        var superAdmin = await NewUserAsync(SystemRoles.SuperAdminId);
        await SaveAsync(db => db.Set<StudentClassAccess>().Add(new StudentClassAccess(student, Class7, superAdmin, At)));

        // Direct SQL: a new profile with a class the Student is not approved for.
        var refused = Assert.Throws<PostgresException>(() => Db.Execute(
            "INSERT INTO identity.student_profiles (user_id, created_by_user_id, created_at, primary_class_id) " +
            $"VALUES ('{student}', '{superAdmin}', now(), '{Class6}')"));
        Assert.Equal(PrimaryClassKey, refused.ConstraintName);

        // Through the domain: the approved class.
        await SaveAsync(async db =>
        {
            var access = await db.Set<StudentClassAccess>().SingleAsync(a => a.StudentUserId == student);
            var profile = new StudentProfile(student, superAdmin);
            profile.SetPrimaryClass(access);
            db.Set<StudentProfile>().Add(profile);
        });

        Assert.Equal(Class7.ToString(), Db.Single($"SELECT primary_class_id FROM identity.student_profiles WHERE user_id = '{student}'"));
    }

    [Fact]
    public async Task DeclaredClass_StaysDescriptive_CreatesNoAccess_AndIsNotThePrimaryClass()
    {
        var (student, superAdmin) = await StudentWithProfileAsync(declaredClassId: Class6);

        Assert.Equal("0", Db.Single($"SELECT count(*) FROM identity.student_class_access WHERE student_user_id = '{student}'"));
        var refused = Assert.Throws<PostgresException>(() =>
            Db.Execute($"UPDATE identity.student_profiles SET primary_class_id = declared_class_id WHERE user_id = '{student}'"));
        Assert.Equal(PrimaryClassKey, refused.ConstraintName);

        InsertStudentClassAccess(student, Class7, superAdmin);
        Db.Execute($"UPDATE identity.student_profiles SET primary_class_id = '{Class7}' WHERE user_id = '{student}'");
        Assert.Equal($"{Class6}|{Class7}", Db.Single($"SELECT declared_class_id || '|' || primary_class_id FROM identity.student_profiles WHERE user_id = '{student}'"));
    }

    // ---------------------------------------------------------------- migration

    [Fact]
    public async Task Migration_DownToM4a_RemovesOnlyM4bObjects_KeepsData_AndUpWorksAgain()
    {
        var (student, superAdmin) = await StudentWithProfileAsync(declaredClassId: Class6);
        InsertStudentClassAccess(student, Class7, superAdmin);
        Db.Execute($"UPDATE identity.student_profiles SET primary_class_id = '{Class7}' WHERE user_id = '{student}'");
        var users = Db.Single("SELECT count(*) FROM identity.users");

        await MigrateAsync(DeclaredClassMigration);
        var atM4a = SchemaSignature();
        Assert.DoesNotContain(atM4a, item => item.Contains("class_access", StringComparison.Ordinal) || item.Contains("primary_class", StringComparison.Ordinal) || item.Contains("ux_users_id_role_id", StringComparison.Ordinal));
        Assert.Equal("10|0", Db.Single($"SELECT (SELECT count(*) FROM identity.permissions) || '|' || (SELECT count(*) FROM identity.permissions WHERE id = '{ManageClassAccessId}')"));
        Assert.Equal(users, Db.Single("SELECT count(*) FROM identity.users"));
        Assert.Equal(Class6.ToString(), Db.Single($"SELECT declared_class_id FROM identity.student_profiles WHERE user_id = '{student}'"));

        await MigrateAsync(null);
        Assert.Equal(
            [DeclaredClassMigration, ClassAccessMigration],
            Db.Column($"SELECT migration_id FROM public.__ef_migrations_history WHERE migration_id <= '{ClassAccessMigration}' ORDER BY migration_id DESC LIMIT 2").Order().ToArray());
        Assert.Equal("0|0|<null>", string.Join("|", Db.Rows(
            "SELECT (SELECT count(*) FROM identity.user_class_access), (SELECT count(*) FROM identity.student_class_access), " +
            $"(SELECT primary_class_id FROM identity.student_profiles WHERE user_id = '{student}')").Single()));

        // Down again gives exactly the M4a schema; then the latest schema for the other tests.
        await MigrateAsync(DeclaredClassMigration);
        Assert.Equal(atM4a, SchemaSignature());
        await MigrateAsync(null);
        Assert.Equal("1", Db.Single($"SELECT count(*) FROM identity.permissions WHERE id = '{ManageClassAccessId}'"));
    }

    // ---------------------------------------------------------------- helpers

    private static Guid RoleId(string role) => SystemRoles.All.Single(r => r.Name == role).Id;

    private List<string> ConstraintsOf(string table) => Db.Column(
        "SELECT conname || '|' || contype::text || CASE WHEN contype = 'f' THEN '|' || confdeltype::text || '|' || confrelid::regclass::text ELSE '' END " +
        $"FROM pg_constraint WHERE conrelid = 'identity.{table}'::regclass AND contype <> 'n' ORDER BY conname"); // PostgreSQL 18 lists NOT NULL as 'n'

    private List<string> IndexesOf(string table) => Db.Column(
        $"SELECT indexname FROM pg_indexes WHERE schemaname = 'identity' AND tablename = '{table}' ORDER BY indexname");

    /// <summary>Columns, constraints and indexes of every schema except the history table.</summary>
    private List<string> SchemaSignature() => Db.Column(
        "SELECT 'col:' || table_schema || '.' || table_name || '.' || column_name || ':' || data_type || ':' || is_nullable || ':' || is_generated FROM information_schema.columns " +
        "WHERE table_schema IN ('identity', 'academic', 'audit', 'platform') " +
        "UNION ALL SELECT 'con:' || conrelid::regclass::text || ':' || conname || ':' || pg_get_constraintdef(oid) FROM pg_constraint WHERE connamespace::regnamespace::text IN ('identity', 'academic', 'audit', 'platform') " +
        "UNION ALL SELECT 'idx:' || schemaname || '.' || indexname || ':' || indexdef FROM pg_indexes WHERE schemaname IN ('identity', 'academic', 'audit', 'platform') " +
        "ORDER BY 1");

    private void InsertUserClassAccess(Guid user, Guid roleId, Guid classId, Guid grantedBy) => Db.Execute(
        "INSERT INTO identity.user_class_access (user_id, role_id, class_id, granted_by, granted_at) " +
        $"VALUES ('{user}', '{roleId}', '{classId}', '{grantedBy}', now())");

    private void InsertStudentClassAccess(Guid student, Guid classId, Guid approvedBy) => Db.Execute(
        "INSERT INTO identity.student_class_access (student_user_id, class_id, status, approved_by, approved_at) " +
        $"VALUES ('{student}', '{classId}', 'Approved', '{approvedBy}', now() - interval '1 hour')");

    private async Task<PostgresException> InRolledBackTransactionAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        await transaction.RollbackAsync();
        return refused;
    }

    private static PostgresException? FindPostgres(Exception? error)
    {
        for (; error is not null; error = error.InnerException)
        {
            if (error is PostgresException postgres)
            {
                return postgres;
            }
        }

        return null;
    }

    private async Task<Guid> NewUserAsync(Guid roleId)
    {
        var user = new ApplicationUser($"s41b-{Guid.NewGuid():N}@example.com", "S4.1b Test", roleId, null);
        await SaveAsync(db => db.Users.Add(user));
        return user.Id;
    }

    private async Task<(Guid Student, Guid SuperAdmin)> StudentWithProfileAsync(Guid? declaredClassId = null)
    {
        var student = await NewUserAsync(SystemRoles.StudentId);
        var superAdmin = await NewUserAsync(SystemRoles.SuperAdminId);
        var profile = new StudentProfile(student, superAdmin);
        profile.DeclareClass(declaredClassId);
        await SaveAsync(db => db.Set<StudentProfile>().Add(profile));
        return (student, superAdmin);
    }

    private Task ChangeAccessAsync(Guid student, Guid classId, Action<StudentClassAccess> change) => SaveAsync(async db =>
        change(await db.Set<StudentClassAccess>().SingleAsync(a => a.StudentUserId == student && a.ClassId == classId)));

    private Task ChangeProfileAndAccessAsync(Guid student, Guid classId, Action<StudentProfile, StudentClassAccess> change) => SaveAsync(async db =>
        change(
            await db.Set<StudentProfile>().SingleAsync(p => p.UserId == student),
            await db.Set<StudentClassAccess>().SingleAsync(a => a.StudentUserId == student && a.ClassId == classId)));

    private Task SaveAsync(Action<AppDbContext> change) => SaveAsync(db =>
    {
        change(db);
        return Task.CompletedTask;
    });

    private async Task SaveAsync(Func<AppDbContext, Task> change)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(_ => change(db));
    }

    private async Task MigrateAsync(string? target)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>().MigrateAsync(target);
    }
}

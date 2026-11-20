using LearningPlatform.UnitTests.TestSupport;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Identity.ClassAccess;
using LearningPlatform.Application.Identity.Me.GetCurrentUser;
using LearningPlatform.Application.Identity.Me.UpdateLanguage;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Application.Identity;

public sealed class MeHandlerTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid SessionId = Guid.NewGuid();

    // ---- GET /me ----

    [Fact]
    public async Task GetCurrentUser_WithoutAProfile_IsUnauthenticated()
    {
        var handler = new GetCurrentUserHandler(new FakeProfile(null), new FakeLocalization("bn"), Reader(new FakeClassReads()));

        Assert.Equal("auth.unauthenticated", (await handler.HandleAsync()).Error!.Code);
    }

    [Theory]
    [InlineData(SystemRoles.SuperAdmin, null, "bn", true)]
    [InlineData(SystemRoles.AcademicAdmin, "en", "en", false)]
    [InlineData(SystemRoles.Student, null, "bn", false)]
    public async Task GetCurrentUser_BuildsTheViewFromTheProfile(string role, string? preferred, string effective, bool allPermissions)
    {
        var profile = new CurrentUserProfile(UserId, SessionId, role, "ada@example.com", "Ada", preferred, RolePermissions.Resolve(role, []));
        var reads = new FakeClassReads();
        var handler = new GetCurrentUserHandler(new FakeProfile(profile), new FakeLocalization("bn"), Reader(reads));

        var view = (await handler.HandleAsync()).Value;

        Assert.Equal((UserId, SessionId, role, "ada@example.com", "Ada", preferred, effective), (view.Id, view.SessionId, view.Role, view.Email, view.FullName, view.PreferredLanguage, view.EffectiveLanguage));
        Assert.Equal(allPermissions ? Permissions.All : [], view.Permissions);

        // S4.3 (D-C): the Student fields only for a Student; every other role reads nothing more.
        Assert.Equal(role == SystemRoles.Student, view.StudentClassAccess is not null);
        Assert.Equal(role == SystemRoles.Student ? 1 : 0, reads.Calls);
    }

    [Fact]
    public async Task GetCurrentUser_Student_ShowsTheEffectiveApprovedClasses_TheDeclaredClass_AndAnApprovedPrimaryClass()
    {
        var profile = new CurrentUserProfile(UserId, SessionId, SystemRoles.Student, "ada@example.com", "Ada", null, []);
        var reads = new FakeClassReads
        {
            Classes = new StudentClasses(
                new ClassAccessAccount(AccountStatus.Active, null, false, true, [AcademicReferenceData.ClassId(9), AcademicReferenceData.ClassId(7)]),
                AcademicReferenceData.ClassId(6),
                AcademicReferenceData.ClassId(9)),
        };
        var handler = new GetCurrentUserHandler(new FakeProfile(profile), new FakeLocalization("bn"), Reader(reads));

        var classes = (await handler.HandleAsync()).Value.StudentClassAccess!;

        Assert.Equal(AcademicReferenceData.ClassId(6), classes.DeclaredClassId); // shown, never an access source
        Assert.Equal([AcademicReferenceData.ClassId(7), AcademicReferenceData.ClassId(9)], classes.ApprovedClassIds); // grade order
        Assert.Equal(AcademicReferenceData.ClassId(9), classes.PrimaryClassId);
    }

    [Fact]
    public async Task GetCurrentUser_ReturnsThePermissionsResolvedForTheRequest()
    {
        // S2.1b: the view shows exactly what the session check resolved; nothing is derived from the role here.
        var profile = new CurrentUserProfile(UserId, SessionId, SystemRoles.Marketing, "ada@example.com", "Ada", null, [Permissions.MarketingManage]);
        var handler = new GetCurrentUserHandler(new FakeProfile(profile), new FakeLocalization("bn"), Reader(new FakeClassReads()));

        Assert.Equal([Permissions.MarketingManage], (await handler.HandleAsync()).Value.Permissions);
    }

    // ---- PUT /me/language ----

    [Theory]
    [InlineData("en", "en")]
    [InlineData("bn", "bn")]
    [InlineData(null, "en")]
    public async Task UpdateLanguage_StoresTheSessionUsersPreference(string? language, string effective)
    {
        var accounts = new FakeAccounts();
        var handler = new UpdateMyLanguageHandler(new FakeTransactionRunner(), accounts, new FakeUser(UserId), new FakeLocalization("en"));

        var result = await handler.HandleAsync(language);

        Assert.Equal(new LanguagePreferenceResponse(language, effective), result.Value);
        Assert.Equal((UserId, language), Assert.Single(accounts.Updates));
    }

    [Theory]
    [InlineData("fr")]
    [InlineData("BN")]
    [InlineData("")]
    public async Task UpdateLanguage_NotAnEnabledLanguage_IsAValidationError_AndChangesNothing(string language)
    {
        var accounts = new FakeAccounts();
        var handler = new UpdateMyLanguageHandler(new FakeTransactionRunner(), accounts, new FakeUser(UserId), new FakeLocalization("bn"));

        var result = await handler.HandleAsync(language);

        Assert.Equal(("validation.failed", ErrorType.Validation), (result.Error!.Code, result.Error.Type));
        Assert.Empty(accounts.Updates);
    }

    [Fact]
    public async Task UpdateLanguage_Anonymous_IsUnauthenticated()
    {
        var accounts = new FakeAccounts();
        var handler = new UpdateMyLanguageHandler(new FakeTransactionRunner(), accounts, new FakeUser(null), new FakeLocalization("bn"));

        Assert.Equal("auth.unauthenticated", (await handler.HandleAsync("en")).Error!.Code);
        Assert.Empty(accounts.Updates);
    }

    [Fact]
    public async Task UpdateLanguage_UserNoLongerExists_IsUnauthenticated()
    {
        var handler = new UpdateMyLanguageHandler(new FakeTransactionRunner(), new FakeAccounts { Exists = false }, new FakeUser(UserId), new FakeLocalization("bn"));

        Assert.Equal("auth.unauthenticated", (await handler.HandleAsync("en")).Error!.Code);
    }

    private static StudentClassAccessReader Reader(FakeClassReads reads) => new(reads, TimeProvider.System);

    /// <summary>The read of the Student fields; counts the queries.</summary>
    private sealed class FakeClassReads : IClassAccessManagementReadQueries
    {
        public StudentClasses? Classes { get; init; }

        public int Calls { get; private set; }

        public Task<StoredClassAccess?> GetStoredAsync(Guid userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<StudentClasses?> GetStudentClassesAsync(Guid studentUserId, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(Classes);
        }
    }

    private sealed class FakeProfile(CurrentUserProfile? profile) : ICurrentUserProfile
    {
        public CurrentUserProfile? Profile => profile;
    }

    private sealed class FakeLocalization(string defaultLanguage) : ILocalizationSettingsReader
    {
        public Task<LocalizationSettings> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LocalizationSettings(defaultLanguage, SupportedLanguages.All));
    }

    private sealed class FakeUser(Guid? userId) : ICurrentUser
    {
        public Guid? UserId => userId;

        public Guid? SessionId => userId is null ? null : MeHandlerTests.SessionId;

        public string? Role => userId is null ? null : SystemRoles.Student;

        public bool IsAuthenticated => userId is not null;
    }

    private sealed class FakeAccounts : IUserAccountService
    {
        public List<(Guid UserId, string? Language)> Updates { get; } = [];

        public bool Exists { get; init; } = true;

        public Task<bool> SetPreferredLanguageAsync(Guid userId, string? languageCode, CancellationToken cancellationToken = default)
        {
            if (Exists)
            {
                Updates.Add((userId, languageCode));
            }

            return Task.FromResult(Exists);
        }

        public Task<bool> LockAndCheckSuperAdminExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<Guid>> CreateWithPasswordAsync(NewUserAccount account, string password, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PasswordResetAccount?> LockForPasswordResetAsync(string email, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PasswordResetAccount?> LockForPasswordResetAsync(Guid userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result<Guid>> CreateInvitedAsync(NewUserAccount account, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<InvitationAccount?> LockForInvitationAsync(Guid userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result> AcceptInvitationAsync(Guid userId, string password, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<StatusChangeAccount?> LockForStatusChangeAsync(Guid userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> LockAndCountOtherActiveSuperAdminsAsync(Guid exceptUserId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ChangeStatusAsync(Guid userId, AccountStatus status, string? reason, DateTimeOffset? suspendedUntil, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<PasswordChangeResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

}

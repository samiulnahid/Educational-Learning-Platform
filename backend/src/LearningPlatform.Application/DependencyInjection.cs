using FluentValidation;
using LearningPlatform.Application.Academic.Common;
using LearningPlatform.Application.Academic.Hierarchy;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Academic.Subjects;
using LearningPlatform.Application.Audit.AuditLogs;
using LearningPlatform.Application.Identity.Authentication.Login;
using LearningPlatform.Application.Identity.Authentication.Logout;
using LearningPlatform.Application.Identity.Authentication.Refresh;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Identity.Bootstrap.BootstrapSuperAdmin;
using LearningPlatform.Application.Identity.ClassAccess;
using LearningPlatform.Application.Identity.Invitations.AcceptInvitation;
using LearningPlatform.Application.Identity.Invitations.CreateInvitation;
using LearningPlatform.Application.Identity.Invitations.ResendInvitation;
using LearningPlatform.Application.Identity.Me.ChangePassword;
using LearningPlatform.Application.Identity.Me.GetCurrentUser;
using LearningPlatform.Application.Identity.Me.Sessions;
using LearningPlatform.Application.Identity.Me.UpdateLanguage;
using LearningPlatform.Application.Identity.PasswordReset.RequestPasswordReset;
using LearningPlatform.Application.Identity.PasswordReset.ResetPassword;
using LearningPlatform.Application.Identity.Roles;
using LearningPlatform.Application.Identity.Roles.UpdateRolePermissions;
using LearningPlatform.Application.Identity.TwoFactor.Enrollment;
using LearningPlatform.Application.Identity.TwoFactor.RecoveryCodes;
using LearningPlatform.Application.Identity.TwoFactor.Verify;
using LearningPlatform.Application.Identity.Users;
using LearningPlatform.Application.Identity.Users.ChangeStatus;
using LearningPlatform.Application.Identity.Users.RevokeSessions;
using LearningPlatform.Application.Platform.Localization.GetLocalizationSettings;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registers Application-layer services: validators and use-case handlers.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);

        // Module use-case handlers are registered here as modules are added.
        services.AddScoped<GetLocalizationSettingsHandler>();
        services.AddScoped<BootstrapSuperAdminHandler>();
        services.AddScoped<LoginHandler>();
        // S2.5: SuperAdmin two-factor authentication.
        services.AddScoped<VerifyTwoFactorHandler>();
        services.AddScoped<SetupTwoFactorHandler>();
        services.AddScoped<EnableTwoFactorHandler>();
        services.AddScoped<RegenerateRecoveryCodesHandler>();
        services.AddScoped<ResetSuperAdminTwoFactorHandler>();
        services.AddScoped<RefreshSessionHandler>();
        services.AddScoped<LogoutHandler>();
        services.AddScoped<GetCurrentUserHandler>();
        services.AddScoped<UpdateMyLanguageHandler>();
        services.AddScoped<RequestPasswordResetHandler>();
        services.AddScoped<ResetPasswordHandler>();
        services.AddScoped<CreateInvitationHandler>();
        services.AddScoped<ResendInvitationHandler>();
        services.AddScoped<AcceptInvitationHandler>();
        services.AddScoped<ListUsersHandler>();
        services.AddScoped<GetUserHandler>();
        services.AddScoped<ChangeUserStatusHandler>();
        services.AddScoped<RevokeUserSessionsHandler>();
        services.AddScoped<ListMySessionsHandler>();
        services.AddScoped<RevokeMySessionHandler>();
        services.AddScoped<RevokeOtherSessionsHandler>();
        services.AddScoped<ChangeMyPasswordHandler>();
        // S4.2 (SZ-04): the real class scope, one per request (scoped), for the API and the Worker alike.
        services.AddScoped<IClassAccessService, ClassAccessService>();
        // S4.3 (SZ-04): class-access management (SuperAdmin) and the Student fields of /me.
        services.AddScoped<GetUserClassAccessHandler>();
        services.AddScoped<ReplaceUserClassAccessHandler>();
        services.AddScoped<StudentClassAccessReader>();
        services.AddScoped<ListRolesHandler>();
        services.AddScoped<ListPermissionsHandler>();
        services.AddScoped<UpdateRolePermissionsHandler>();
        services.AddScoped<ListAuditLogsHandler>();
        services.AddScoped<GetAuditLogHandler>();

        // L1.2a: Academic structure (subjects; chapters, topics and subtopics follow in L1.2b).
        services.AddScoped<AcademicLanguageContextProvider>();
        services.AddScoped<SubjectCommands>();
        services.AddScoped<ListEditionsHandler>();
        services.AddScoped<ListClassesHandler>();
        services.AddScoped<ListSubjectsHandler>();
        services.AddScoped<GetSubjectHandler>();
        services.AddScoped<CreateSubjectHandler>();
        services.AddScoped<UpdateSubjectHandler>();
        services.AddScoped<SaveSubjectTranslationHandler>();
        services.AddScoped<RemoveSubjectTranslationHandler>();
        services.AddScoped<SubjectLifecycleHandler>();
        services.AddScoped<ReorderSubjectsHandler>();

        // C.1a: Student academic browsing (read-only, the signed-in Student's approved classes only).
        services.AddScoped<StudentClassScope>();
        services.AddScoped<ListMyClassesHandler>();
        services.AddScoped<ListMySubjectsHandler>();
        services.AddScoped<GetMySubjectHandler>();
        services.AddScoped<ListMyChaptersHandler>();
        services.AddScoped<GetMyChapterHandler>();
        services.AddScoped<ListMyTopicsHandler>();

        // L1.2b: chapters, topics and subtopics.
        services.AddScoped<HierarchyCommands>();
        services.AddScoped<ListNodesHandler>();
        services.AddScoped<GetNodeHandler>();
        services.AddScoped<CreateNodeHandler>();
        services.AddScoped<SaveNodeTranslationHandler>();
        services.AddScoped<RemoveNodeTranslationHandler>();
        services.AddScoped<NodeLifecycleHandler>();
        services.AddScoped<ReorderNodesHandler>();

        // C0: content governance (admin only; no Student endpoint).
        services.AddScoped<Content.ContentAccess>();
        services.AddScoped<Content.ContentCommands>();
        services.AddScoped<Content.Items.ContentItemReads>();
        services.AddScoped<Content.Order.ContentLessonOrderHandlers>();
        services.AddScoped<Content.Items.ContentItemHandlers>();
        services.AddScoped<Content.Versions.ContentVersionHandlers>();
        // OB-61: files attached to content versions (private storage, streamed through the API).
        services.AddScoped<Content.Assets.ContentAssetHandlers>();
        // C.2: Student reads of published content (approved class access; previews or an entitlement).
        services.AddScoped<Content.Student.StudentContentHandlers>();
        services.AddScoped<Content.Student.StudentVideoPlaybackHandlers>();
        // L4/L5: the question bank (governed content), practice quizzes (admin) and Student attempts.
        services.AddScoped<Content.Questions.QuestionHandlers>();
        services.AddScoped<Content.Questions.CqQuestionHandlers>();
        // L3.1: video lessons (the provider and the limits are registered by Infrastructure).
        services.AddScoped<Content.Videos.ContentVideoHandlers>();
        services.AddScoped<Assessment.Quizzes.QuizHandlers>();
        services.AddScoped<Assessment.Attempts.StudentQuizHandlers>();
        services.AddScoped<Assessment.Tests.TestHandlers>();
        services.AddScoped<Assessment.Attempts.StudentTestHandlers>();
        services.AddScoped<Assessment.Attempts.TestAttemptFinisher>();
        services.AddScoped<Assessment.Progress.StudentProgressHandlers>();
        services.AddScoped<Assessment.Mistakes.StudentMistakeHandlers>();
        services.AddScoped<Assessment.Mistakes.StudentRevisionHandlers>();
        services.AddScoped<StudentTools.StudentToolTargets>();
        services.AddScoped<StudentTools.StudentBookmarkHandlers>();
        services.AddScoped<StudentTools.StudentNoteHandlers>();
        services.AddScoped<Assessment.Grading.CqGradingHandlers>();

        // OB-61 object tracking: the budgets are checked once at start-up; the cleanup run is the Worker's hourly job
        // (its persistence and the file store come from Infrastructure).
        Content.Assets.Objects.ContentOperationBudget.Validate();
        var assetObjectCleanup = new Content.Assets.Objects.AssetObjectCleanupSettings();
        assetObjectCleanup.Validate();
        services.AddSingleton(assetObjectCleanup);
        services.AddScoped<Content.Assets.Objects.CleanUpAssetObjectsHandler>();

        // L3.2a B2: the video status synchronization run (the Worker's minute job, registered by the Worker only when
        // the provider is Cloudflare Stream; its persistence and the provider come from Infrastructure). The limits are
        // checked once at start-up.
        var videoStatusSync = new Content.Videos.StatusSync.VideoStatusSyncSettings();
        videoStatusSync.Validate();
        services.AddSingleton(videoStatusSync);
        services.AddScoped<Content.Videos.StatusSync.SyncVideoStatusesHandler>();

        // G1 Email Outbox, S1: the transactional outbox (no email flow uses it yet; moving the flows is slice S5).
        services.AddScoped<Notification.INotificationOutbox, Notification.NotificationOutbox>();

        // G1 Email Outbox, S2: one dispatch cycle (nothing schedules it yet: Hangfire is S4). Its settings (S3: the
        // configurable retry delays within G1-4), retry jitter and metrics are registered by Infrastructure.
        services.AddScoped<Notification.Dispatch.DispatchDueMessagesHandler>();

        return services;
    }
}

using System.Globalization;
using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Assessment.Attempts;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Student;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Application.Subscription;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;

namespace LearningPlatform.Application.Assessment.Mistakes;

/// <summary>
/// L8a "My mistakes" (owner decisions 1–9, 2026-12-20): the signed-in Student's own MCQ mistakes, read-only.
/// <list type="bullet">
/// <item><b>Scope:</b> the Student is the session's user; the classes are the Student's <b>current</b> approved classes,
/// resolved on every request (a class outside them is <c>404 academic.class.not_found</c>; the mistakes of a revoked class
/// are not shown). Reading the log needs no subscription: like a submitted attempt, it is the Student's own result, and it
/// shows only the question's stem (never its options, key or explanation).</item>
/// <item><b>Mistakes:</b> one per question version (decision 2), derived from the graded answers (see
/// <see cref="IStudentMistakeReadQueries"/>); a test's answers count only once its results are released (decision 4).
/// Attempts past their deadline are finished first (the same audited path as the test list), so they count.</item>
/// </list>
/// </summary>
public sealed class StudentMistakeHandlers(
    StudentClassScope studentScope,
    ICurrentUser currentUser,
    IStudentMistakeReadQueries mistakes,
    IRevisionAttemptReadQueries revisions,
    IQuizReadQueries quizzes,
    IContentReadQueries content,
    ISubscriptionEntitlements entitlements,
    StudentTestHandlers studentTests,
    ILocalizationSettingsReader localization,
    TimeProvider timeProvider)
{
    private Guid StudentId => currentUser.UserId ?? Guid.Empty;

    /// <summary><c>GET /me/mistakes/summary</c>: the counts of every approved class in grade order (none: an empty list).</summary>
    public async Task<StudentMistakeSummaryResponse> SummaryAsync(CancellationToken cancellationToken = default)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (approved.Count == 0)
        {
            return new StudentMistakeSummaryResponse([]);
        }

        await studentTests.FinishExpiredAttemptsAsync(cancellationToken);
        var rows = (await mistakes.ListAsync(StudentId, approved.ToArray(), timeProvider.GetUtcNow(), cancellationToken)).ToLookup(row => row.ClassId);
        var inProgress = await revisions.FindInProgressByClassAsync(StudentId, approved.ToArray(), cancellationToken);
        var classes = new List<StudentClassMistakeSummaryResponse>();
        foreach (var classId in approved)
        {
            var ofClass = rows[classId].ToArray();
            var revisable = 0;
            if (ofClass.Any(row => row.IsOpen))
            {
                var pool = await MistakeAvailability.PoolAsync(quizzes, classId, cancellationToken);
                var subscribed = await entitlements.HasActiveEntitlementAsync(StudentId, classId, cancellationToken);
                revisable = ofClass.Count(row => MistakeAvailability.Of(row, pool, subscribed) == RevisionAvailability.Available);
            }

            classes.Add(new StudentClassMistakeSummaryResponse(
                classId,
                StudentAcademicText.GradeOf(classId),
                ofClass.Count(row => row.IsOpen),
                ofClass.Count(row => !row.IsOpen),
                revisable,
                inProgress.TryGetValue(classId, out var attemptId) ? attemptId : null));
        }

        return new StudentMistakeSummaryResponse(classes.OrderBy(summary => summary.Grade).ToArray());
    }

    /// <summary>
    /// <c>GET /me/mistakes</c>: the mistakes of one approved class, latest wrong answer first (then by version), paged.
    /// The aggregation is in SQL; one Student's mistakes of one class are filtered and paged here.
    /// </summary>
    public async Task<Result<PagedResponse<StudentMistakeResponse>>> ListAsync(StudentMistakeListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var classId = request.ClassId!.Value;
        if (!(await studentScope.GetApprovedClassIdsAsync(cancellationToken)).Contains(classId))
        {
            return AcademicErrors.ClassNotFound;
        }

        await studentTests.FinishExpiredAttemptsAsync(cancellationToken);
        var all = await mistakes.ListAsync(StudentId, [classId], timeProvider.GetUtcNow(), cancellationToken);
        var filtered = all
            .Where(row => request.Status switch
            {
                StudentMistakeListRequestRules.Open => row.IsOpen,
                StudentMistakeListRequestRules.Resolved => !row.IsOpen,
                _ => true,
            })
            .OrderByDescending(row => row.LastWrongAt)
            .ThenBy(row => row.VersionId)
            .ToArray();
        var page = filtered.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToArray();

        var pool = page.Any(row => row.IsOpen) ? await MistakeAvailability.PoolAsync(quizzes, classId, cancellationToken) : new Dictionary<Guid, Guid>();
        var subscribed = page.Any(row => row.IsOpen) && await entitlements.HasActiveEntitlementAsync(StudentId, classId, cancellationToken);
        var languages = (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, (await localization.GetAsync(cancellationToken)).DefaultLanguage);
        var stems = (await content.GetTranslationsAsync(page.Select(row => row.VersionId).ToArray(), cancellationToken))
            .ToLookup(text => text.VersionId, text => text.Text);

        return new PagedResponse<StudentMistakeResponse>(
            page.Select(row =>
            {
                var stem = StudentContentHandlers.Choose(stems[row.VersionId].Select(text => (text.LanguageCode, text.Body)).ToArray(), languages);
                return new StudentMistakeResponse(
                    row.VersionId,
                    row.ItemId,
                    row.ClassId,
                    row.IsOpen ? StudentMistakeListRequestRules.Open : StudentMistakeListRequestRules.Resolved,
                    row.WrongCount,
                    row.FirstWrongAt,
                    row.LastWrongAt,
                    row.ResolvedAt,
                    stem.Text,
                    stem.Language,
                    stem.Language != languages.Item1,
                    MistakeAvailability.Of(row, pool, subscribed)?.ToString(),
                    row.LastWrongKind.ToString(),
                    row.LastWrongAttemptId);
            }).ToArray(),
            request.Page,
            request.PageSize,
            filtered.Length);
    }
}

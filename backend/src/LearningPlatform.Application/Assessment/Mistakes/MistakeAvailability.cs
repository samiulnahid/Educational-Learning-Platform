using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Assessment.Mistakes;

/// <summary>Whether an open mistake can be practised now (see <see cref="Contracts.Assessment.StudentMistakeResponse.Revision"/>).</summary>
internal enum RevisionAvailability
{
    Available,
    Locked,
    Updated,
    Unavailable,
}

/// <summary>
/// The revision rule of a mistake (decisions 5 and 6): the same pool as practice, so its version must still be the
/// Published version of an active McqQuestion item of the class whose anchor chain is visible, and never a question
/// reserved for tests; then the practice access rule: an active subscription entitlement for the class, or the free-preview
/// exception (the Student met the question in a quiz or test that is a free preview now).
/// </summary>
internal static class MistakeAvailability
{
    /// <summary>The class's practice pool (OB-42; excludes reserved questions): each item's Published version.</summary>
    public static async Task<IReadOnlyDictionary<Guid, Guid>> PoolAsync(IQuizReadQueries quizzes, Guid classId, CancellationToken cancellationToken) =>
        (await quizzes.GetPoolAsync(classId, ContentAnchorKind.Class, classId, cancellationToken))
            .DistinctBy(question => question.ItemId)
            .ToDictionary(question => question.ItemId, question => question.VersionId);

    /// <summary><c>null</c> for a resolved mistake.</summary>
    public static RevisionAvailability? Of(MistakeRow mistake, IReadOnlyDictionary<Guid, Guid> pool, bool subscribed)
    {
        if (!mistake.IsOpen)
        {
            return null;
        }

        if (!pool.TryGetValue(mistake.ItemId, out var current))
        {
            return RevisionAvailability.Unavailable;
        }

        if (current != mistake.VersionId)
        {
            return RevisionAvailability.Updated;
        }

        return subscribed || mistake.PreviewSourced ? RevisionAvailability.Available : RevisionAvailability.Locked;
    }
}

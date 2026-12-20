using System.Security.Cryptography;

namespace LearningPlatform.Application.Assessment;

/// <summary>Where a test's window stands at an instant (the Student view).</summary>
public enum TestWindowState
{
    Upcoming,
    Open,
    Closed,
}

/// <summary>
/// The pure time rules of L6.1 tests (owner decisions of 2026-12-15). The server's clock is the only authority (client
/// timers are display only; no grace period): an attempt may start while <c>OpensAt ≤ now &lt; ClosesAt</c>; its deadline
/// is <c>min(start + duration, ClosesAt)</c>; an answer is saved only before the deadline; results and the answer key are
/// released once the window has closed (<c>now ≥ ClosesAt</c>).
/// </summary>
public static class TestSchedule
{
    public static TestWindowState StateAt(TestSettings settings, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return now < settings.OpensAt ? TestWindowState.Upcoming
            : now < settings.ClosesAt ? TestWindowState.Open
            : TestWindowState.Closed;
    }

    public static DateTimeOffset DeadlineFor(TestSettings settings, DateTimeOffset startedAt)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var byDuration = startedAt.AddMinutes(settings.DurationMinutes);
        return byDuration < settings.ClosesAt ? byDuration : settings.ClosesAt;
    }

    /// <summary>Whether an answer may still be saved or the attempt submitted (strictly before the deadline).</summary>
    public static bool IsBeforeDeadline(DateTimeOffset deadlineAt, DateTimeOffset now) => now < deadlineAt;

    public static bool ResultsReleased(TestSettings settings, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return now >= settings.ClosesAt;
    }

    /// <summary>
    /// L6.3: an MCQ-only test releases its results when its window closes (L6.1, unchanged; L6-D20); a test with CQs only
    /// by the explicit release, once every CQ answer is graded (L6-D17).
    /// </summary>
    public static bool ResultsReleased(TestRow test, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(test);
        return ResultsReleased(test.HasCqQuestions, test.ResultsReleasedAt, test.Settings.ClosesAt, now);
    }

    /// <summary>The same rule from the bare facts (L7a progress reads project only these, not the whole test).</summary>
    public static bool ResultsReleased(bool hasCqQuestions, DateTimeOffset? resultsReleasedAt, DateTimeOffset closesAt, DateTimeOffset now) =>
        hasCqQuestions ? resultsReleasedAt is not null : now >= closesAt;

    /// <summary>The positions 1…count in a random order: the Student's question order (each test question once).</summary>
    public static int[] ShuffledPositions(int count)
    {
        var order = Enumerable.Range(1, count).ToArray();
        RandomNumberGenerator.Shuffle(order.AsSpan());
        return order;
    }

    /// <summary>
    /// Whether the settings are acceptable on their own: 1–600 minutes, 1–10 attempts, the window opening before it
    /// closes. Times are compared as instants (UTC).
    /// </summary>
    public static bool AreValid(int durationMinutes, DateTimeOffset opensAt, DateTimeOffset closesAt, int maxAttempts) =>
        durationMinutes is >= 1 and <= Domain.Assessment.TestRules.MaxDurationMinutes
        && maxAttempts is >= 1 and <= Domain.Assessment.TestRules.MaxAttempts
        && opensAt < closesAt;
}

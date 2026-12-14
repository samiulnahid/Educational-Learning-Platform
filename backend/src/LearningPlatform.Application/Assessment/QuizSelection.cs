using System.Security.Cryptography;
using LearningPlatform.Application.Content.Questions;

namespace LearningPlatform.Application.Assessment;

/// <summary>
/// The pure rules of quiz selection and grading (L5; OB-42, 2026-12-14). Questions are picked from the published pool
/// per rule (difficulty rules first, then the "any difficulty" rules from what is left, so a feasible quiz is always
/// filled), never twice; the question order and each question's option order are shuffled for every new attempt.
/// Grading: a question is correct exactly when the selected options are the correct options (single or multiple).
/// </summary>
public static class QuizSelection
{
    /// <summary>For each rule, how many pool questions match it on its own (shown to administrators).</summary>
    public static int[] Available(IReadOnlyList<QuizRuleRow> rules, IReadOnlyList<PoolQuestion> pool) =>
        rules.Select(rule => pool.Count(question => rule.Difficulty is null || question.Difficulty == rule.Difficulty)).ToArray();

    /// <summary>Whether the rules can be filled from the pool (the same order as <see cref="Select"/>).</summary>
    public static bool CanFill(IReadOnlyList<QuizRuleRow> rules, IReadOnlyList<PoolQuestion> pool) => Pick(rules, pool, shuffle: false) is not null;

    /// <summary>A random selection in a random order; <c>null</c> when the pool cannot fill the rules.</summary>
    public static PoolQuestion[]? Select(IReadOnlyList<QuizRuleRow> rules, IReadOnlyList<PoolQuestion> pool)
    {
        var picked = Pick(rules, pool, shuffle: true);
        if (picked is null)
        {
            return null;
        }

        RandomNumberGenerator.Shuffle(picked.AsSpan());
        return picked;
    }

    /// <summary>The option ids of a question in a random order.</summary>
    public static Guid[] ShuffleOptions(QuestionContent question)
    {
        var order = question.Options.Select(option => option.Id).ToArray();
        RandomNumberGenerator.Shuffle(order.AsSpan());
        return order;
    }

    /// <summary>Whether more than one option is correct (the Student then may select several); never which ones.</summary>
    public static bool SelectsMultiple(QuestionContent question) => question.Options.Count(option => option.IsCorrect) > 1;

    /// <summary>Correct exactly when the selected set equals the correct set.</summary>
    public static bool IsCorrect(QuestionContent question, IReadOnlyCollection<Guid> selected)
    {
        var correct = question.Options.Where(option => option.IsCorrect).Select(option => option.Id).ToHashSet();
        return selected.Count == correct.Count && selected.All(correct.Contains);
    }

    private static PoolQuestion[]? Pick(IReadOnlyList<QuizRuleRow> rules, IReadOnlyList<PoolQuestion> pool, bool shuffle)
    {
        var remaining = pool.DistinctBy(question => question.ItemId).ToList();
        var picked = new List<PoolQuestion>();
        foreach (var rule in rules.OrderBy(rule => rule.Difficulty is null ? 1 : 0))
        {
            var candidates = remaining.Where(question => rule.Difficulty is null || question.Difficulty == rule.Difficulty).ToArray();
            if (candidates.Length < rule.QuestionCount)
            {
                return null;
            }

            if (shuffle)
            {
                RandomNumberGenerator.Shuffle(candidates.AsSpan());
            }

            var chosen = candidates.Take(rule.QuestionCount).ToArray();
            picked.AddRange(chosen);
            var chosenIds = chosen.Select(question => question.ItemId).ToHashSet();
            remaining.RemoveAll(question => chosenIds.Contains(question.ItemId));
        }

        return picked.ToArray();
    }
}

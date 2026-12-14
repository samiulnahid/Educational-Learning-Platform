using LearningPlatform.Application.Assessment;
using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.UnitTests.Application.Assessment;

/// <summary>L5 selection and grading (OB-42, 2026-12-14) without a database: rule filling, distinct items, shuffling and set-equality grading.</summary>
public sealed class QuizSelectionTests
{
    [Fact]
    public void Select_FillsDifficultyRulesFirst_ThenAnyFromTheRest_WithoutRepeatingAnItem()
    {
        var hard = Question(QuestionDifficulty.Hard);
        var easy = Question(QuestionDifficulty.Easy);
        // The "any" rule is listed first; a greedy fill in list order could take the only Hard question.
        IReadOnlyList<QuizRuleRow> rules = [new(null, 1), new(QuestionDifficulty.Hard, 1)];

        for (var round = 0; round < 20; round++)
        {
            var picked = QuizSelection.Select(rules, [hard, easy, hard with { VersionId = Guid.NewGuid() }]);
            Assert.NotNull(picked);
            Assert.Equal(2, picked.Length);
            Assert.Equal(2, picked.Select(question => question.ItemId).Distinct().Count());
            Assert.Contains(picked, question => question.ItemId == hard.ItemId);
        }
    }

    [Fact]
    public void CanFill_And_Select_RefuseAPoolThatIsTooSmall()
    {
        IReadOnlyList<QuizRuleRow> rules = [new(QuestionDifficulty.Easy, 2)];
        IReadOnlyList<PoolQuestion> pool = [Question(QuestionDifficulty.Easy), Question(QuestionDifficulty.Medium)];

        Assert.False(QuizSelection.CanFill(rules, pool));
        Assert.Null(QuizSelection.Select(rules, pool));
        Assert.Equal([1], QuizSelection.Available(rules, pool));
        Assert.True(QuizSelection.CanFill([new(null, 2)], pool));
    }

    [Fact]
    public void Available_CountsEachRuleOnItsOwn()
    {
        IReadOnlyList<PoolQuestion> pool = [Question(QuestionDifficulty.Easy), Question(QuestionDifficulty.Hard), Question(QuestionDifficulty.Hard)];

        Assert.Equal([2, 3, 0], QuizSelection.Available([new(QuestionDifficulty.Hard, 1), new(null, 1), new(QuestionDifficulty.Medium, 1)], pool));
    }

    [Fact]
    public void Select_And_ShuffleOptions_ProduceDifferentOrders()
    {
        var pool = Enumerable.Range(0, 10).Select(_ => Question(QuestionDifficulty.Medium)).ToArray();
        var question = Content(8, 0);
        var selections = new HashSet<string>();
        var orders = new HashSet<string>();

        for (var round = 0; round < 30; round++)
        {
            selections.Add(string.Join(",", QuizSelection.Select([new(null, 5)], pool)!.Select(item => item.ItemId)));
            var order = QuizSelection.ShuffleOptions(question);
            Assert.Equal(question.Options.Select(option => option.Id).Order(), order.Order());
            orders.Add(string.Join(",", order));
        }

        Assert.True(selections.Count > 1);
        Assert.True(orders.Count > 1);
    }

    [Fact]
    public void IsCorrect_IsSetEquality_AndSelectsMultipleOnlyWithSeveralKeys()
    {
        var single = Content(4, 1);
        var multiple = Content(4, 0, 2);
        var ids = multiple.Options.Select(option => option.Id).ToArray();

        Assert.False(QuizSelection.SelectsMultiple(single));
        Assert.True(QuizSelection.SelectsMultiple(multiple));
        Assert.True(QuizSelection.IsCorrect(single, [single.Options[1].Id]));
        Assert.False(QuizSelection.IsCorrect(single, []));
        Assert.False(QuizSelection.IsCorrect(single, [single.Options[0].Id]));
        Assert.True(QuizSelection.IsCorrect(multiple, [ids[2], ids[0]]));
        Assert.False(QuizSelection.IsCorrect(multiple, [ids[0]]));
        Assert.False(QuizSelection.IsCorrect(multiple, [ids[0], ids[2], ids[3]]));
        Assert.False(QuizSelection.IsCorrect(multiple, [ids[0], ids[1]]));
    }

    [Fact]
    public void IsCompleteIn_NeedsTwoToEightOptions_AKey_AndEveryOptionInTheLanguage()
    {
        Assert.True(Content(2, 0).IsCompleteIn("en"));
        Assert.False(Content(1, 0).IsCompleteIn("en"));
        Assert.False(Content(9, 0).IsCompleteIn("en"));
        Assert.False(Content(3).IsCompleteIn("en"));
        Assert.False(Content(3, 0).IsCompleteIn("bn"));
        var copy = Content(3, 0).WithNewOptionIds();
        Assert.Equal(3, copy.Options.Select(option => option.Id).Distinct().Count());
    }

    private static PoolQuestion Question(QuestionDifficulty difficulty) => new(Guid.NewGuid(), Guid.NewGuid(), difficulty);

    private static QuestionContent Content(int options, params int[] correct) =>
        new(QuestionDifficulty.Medium, [],
            Enumerable.Range(0, options).Select(index => new QuestionOptionContent(Guid.NewGuid(), correct.Contains(index), [new("en", $"Option {index}")])).ToArray(),
            []);
}

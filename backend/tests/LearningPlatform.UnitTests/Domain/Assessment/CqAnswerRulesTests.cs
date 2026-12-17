using LearningPlatform.Domain.Assessment;

namespace LearningPlatform.UnitTests.Domain.Assessment;

/// <summary>L6.3 (L6-D12, L6-D13): typed CQ answers up to 5,000 characters, grades in whole marks, comments up to 2,000.</summary>
public sealed class CqAnswerRulesTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    public void NormalizeAnswer_EmptyOrWhitespace_ClearsTheAnswer(string? text)
    {
        Assert.Null(CqAnswerRules.NormalizeAnswer(text, out var invalid));
        Assert.False(invalid);
    }

    [Fact]
    public void NormalizeAnswer_TrimsAndComposesToNfc()
    {
        Assert.Equal("café", CqAnswerRules.NormalizeAnswer("  café \n", out var invalid));
        Assert.False(invalid);
    }

    [Fact]
    public void NormalizeAnswer_AtTheLimit_IsKept_AndOneCharacterMore_IsInvalid()
    {
        Assert.Equal(5000, CqAnswerRules.NormalizeAnswer(new string('a', 5000), out var atLimit)!.Length);
        Assert.False(atLimit);
        Assert.Null(CqAnswerRules.NormalizeAnswer(new string('a', 5001), out var over));
        Assert.True(over);
    }

    [Fact]
    public void NormalizeAnswer_CountsAfterTrimmingAndComposition()
    {
        // 4,999 letters plus a decomposed é (two code units) compose to 5,000 characters.
        Assert.Equal(5000, CqAnswerRules.NormalizeAnswer("  " + new string('a', 4999) + "é  ", out var invalid)!.Length);
        Assert.False(invalid);
    }

    [Fact]
    public void NormalizeAnswer_WithANulCharacter_IsInvalid()
    {
        Assert.Null(CqAnswerRules.NormalizeAnswer("a\0b", out var invalid));
        Assert.True(invalid);
    }

    [Fact]
    public void NormalizeComment_HasItsOwnLimit()
    {
        Assert.Equal(2000, CqAnswerRules.NormalizeComment(new string('c', 2000), out var atLimit)!.Length);
        Assert.False(atLimit);
        Assert.Null(CqAnswerRules.NormalizeComment(new string('c', 2001), out var over));
        Assert.True(over);
        Assert.Null(CqAnswerRules.NormalizeComment("  ", out var blank));
        Assert.False(blank);
    }

    [Theory]
    [InlineData(0, 3, true)]
    [InlineData(3, 3, true)]
    [InlineData(4, 3, false)]
    [InlineData(-1, 3, false)]
    [InlineData(0, 0, true)]
    public void IsValidMarks_WholeMarksFromZeroToTheMaximum(int marks, int maxMarks, bool expected) =>
        Assert.Equal(expected, CqAnswerRules.IsValidMarks(marks, maxMarks));
}

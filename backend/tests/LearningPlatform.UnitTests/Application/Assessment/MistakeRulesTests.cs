using LearningPlatform.Application.Assessment.Mistakes;
using LearningPlatform.Contracts.Assessment;

namespace LearningPlatform.UnitTests.Application.Assessment;

/// <summary>L8a: the revision availability of a mistake and the request rules of the mistake log and revision start.</summary>
public sealed class MistakeRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Item = Guid.NewGuid();
    private static readonly Guid Version = Guid.NewGuid();

    private static MistakeRow Mistake(bool open = true, bool preview = false) =>
        new(Version, Item, Guid.NewGuid(), 1, Now, Now, open, open ? null : Now, MistakeSourceKind.Quiz, Guid.NewGuid(), preview);

    private static Dictionary<Guid, Guid> Pool(Guid version) => new() { [Item] = version };

    [Fact]
    public void Of_ResolvedMistake_ReturnsNull() =>
        Assert.Null(MistakeAvailability.Of(Mistake(open: false), Pool(Version), subscribed: true));

    [Fact]
    public void Of_NotInPool_IsUnavailableEvenWhenSubscribed() =>
        Assert.Equal(RevisionAvailability.Unavailable, MistakeAvailability.Of(Mistake(), new Dictionary<Guid, Guid>(), subscribed: true));

    [Fact]
    public void Of_PoolHoldsANewerVersion_IsUpdated() =>
        Assert.Equal(RevisionAvailability.Updated, MistakeAvailability.Of(Mistake(preview: true), Pool(Guid.NewGuid()), subscribed: true));

    [Theory]
    [InlineData(true, false, "Available")]
    [InlineData(false, true, "Available")]
    [InlineData(false, false, "Locked")]
    public void Of_CurrentVersion_NeedsEntitlementOrPreview(bool subscribed, bool preview, string expected) =>
        Assert.Equal(expected, MistakeAvailability.Of(Mistake(preview: preview), Pool(Version), subscribed).ToString());

    [Theory]
    [InlineData(null, true)]
    [InlineData("Open", true)]
    [InlineData("Resolved", true)]
    [InlineData("open", false)]
    [InlineData("All", false)]
    [InlineData("", false)]
    public void ListValidator_Status_AcceptsOnlyExactNames(string? status, bool valid) =>
        Assert.Equal(valid, new StudentMistakeListRequestValidator().Validate(new StudentMistakeListRequest { ClassId = Guid.NewGuid(), Status = status }).IsValid);

    [Fact]
    public void ListValidator_MissingOrEmptyClass_IsInvalid()
    {
        var validator = new StudentMistakeListRequestValidator();
        Assert.False(validator.Validate(new StudentMistakeListRequest()).IsValid);
        Assert.False(validator.Validate(new StudentMistakeListRequest { ClassId = Guid.Empty }).IsValid);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public void StartValidator_QuestionCount_IsOneToFifty(int count, bool valid) =>
        Assert.Equal(valid, new StartRevisionRequestValidator().Validate(new StartRevisionRequest(Guid.NewGuid(), count)).IsValid);

    [Fact]
    public void StartValidator_EmptyClass_IsInvalid() =>
        Assert.False(new StartRevisionRequestValidator().Validate(new StartRevisionRequest(Guid.Empty, 5)).IsValid);
}

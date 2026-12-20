using FluentValidation;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.UnitTests.Application.Content;

/// <summary>C0 rules without a database: the state machine, the read rules (C0 §6), reviewer independence, strict enum parsing, tokens, text normalization and the request validators.</summary>
public sealed class ContentRulesTests
{
    private static readonly Guid Author = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    // ---------------------------------------------------------------- state machine

    public static TheoryData<ContentVersionState, ContentVersionState> Allowed => new()
    {
        { ContentVersionState.Draft, ContentVersionState.Submitted },
        { ContentVersionState.Draft, ContentVersionState.Archived },
        { ContentVersionState.Submitted, ContentVersionState.Retracted },
        { ContentVersionState.Submitted, ContentVersionState.RevisionRequested },
        { ContentVersionState.Submitted, ContentVersionState.Published },
        { ContentVersionState.Retracted, ContentVersionState.Archived },
        { ContentVersionState.Published, ContentVersionState.Superseded },
        { ContentVersionState.Published, ContentVersionState.Withdrawn },
        { ContentVersionState.Superseded, ContentVersionState.Published },
    };

    [Theory]
    [MemberData(nameof(Allowed))]
    public void IsAllowedTransition_Whitelisted_IsTrue(ContentVersionState from, ContentVersionState to) =>
        Assert.True(ContentWorkflowPolicy.IsAllowedTransition(from, to));

    [Fact]
    public void IsAllowedTransition_EverythingElse_IsFalse()
    {
        var allowed = Allowed.Select(row => ((ContentVersionState)row[0], (ContentVersionState)row[1])).ToHashSet();
        foreach (var from in Enum.GetValues<ContentVersionState>())
        {
            foreach (var to in Enum.GetValues<ContentVersionState>())
            {
                Assert.Equal(allowed.Contains((from, to)), ContentWorkflowPolicy.IsAllowedTransition(from, to));
            }
        }

        // Final states have no way out.
        foreach (var final in new[] { ContentVersionState.Withdrawn, ContentVersionState.Archived, ContentVersionState.RevisionRequested })
        {
            Assert.All(Enum.GetValues<ContentVersionState>(), to => Assert.False(ContentWorkflowPolicy.IsAllowedTransition(final, to)));
        }
    }

    [Theory]
    [InlineData(ContentVersionState.Draft, true)]
    [InlineData(ContentVersionState.Submitted, true)]
    [InlineData(ContentVersionState.Retracted, false)]
    [InlineData(ContentVersionState.Published, false)]
    [InlineData(ContentVersionState.Archived, false)]
    public void IsOpen_OnlyDraftAndSubmitted(ContentVersionState state, bool open) => Assert.Equal(open, ContentWorkflowPolicy.IsOpen(state));

    // ---------------------------------------------------------------- independence (I-11)

    [Fact]
    public void IsIndependent_TheAuthorAndAnAnonymousCaller_AreNever()
    {
        Assert.False(ContentWorkflowPolicy.IsIndependent(Author, Author));
        Assert.False(ContentWorkflowPolicy.IsIndependent(Guid.Empty, Author));
        Assert.True(ContentWorkflowPolicy.IsIndependent(Other, Author));
    }

    // ---------------------------------------------------------------- read rules (C0 §6)

    [Theory]
    [InlineData(ContentVersionState.Draft, false, false, false)]
    [InlineData(ContentVersionState.Draft, false, true, false)]
    [InlineData(ContentVersionState.Archived, false, true, false)]
    [InlineData(ContentVersionState.Archived, true, true, true)]
    [InlineData(ContentVersionState.Archived, true, false, false)]
    [InlineData(ContentVersionState.Retracted, true, true, true)]
    [InlineData(ContentVersionState.Retracted, true, false, false)]
    [InlineData(ContentVersionState.Submitted, true, false, true)]
    [InlineData(ContentVersionState.RevisionRequested, true, false, true)]
    [InlineData(ContentVersionState.Published, true, false, true)]
    [InlineData(ContentVersionState.Superseded, true, false, true)]
    [InlineData(ContentVersionState.Withdrawn, true, false, true)]
    public void CanSee_SomeoneElse_FollowsTheReadRules(ContentVersionState state, bool wasSubmitted, bool canReview, bool visible) =>
        Assert.Equal(visible, ContentWorkflowPolicy.CanSee(state, wasSubmitted, Author, new ContentViewer(Other, IsSuperAdmin: false, canReview)));

    [Fact]
    public void CanSee_TheAuthorAndSuperAdmin_SeeEverything()
    {
        foreach (var state in Enum.GetValues<ContentVersionState>())
        {
            Assert.True(ContentWorkflowPolicy.CanSee(state, false, Author, new ContentViewer(Author, false, false)));
            Assert.True(ContentWorkflowPolicy.CanSee(state, false, Author, new ContentViewer(Other, true, false)));
        }
    }

    [Fact]
    public void HasAnyContentPermission_AnyOfTheFour()
    {
        Assert.False(ContentWorkflowPolicy.HasAnyContentPermission(null));
        Assert.False(ContentWorkflowPolicy.HasAnyContentPermission([Permissions.AcademicManage]));
        foreach (var permission in new[] { Permissions.ContentAuthor, Permissions.ContentReview, Permissions.ContentWithdraw, Permissions.ContentPreview })
        {
            Assert.True(ContentWorkflowPolicy.HasAnyContentPermission([permission]));
        }
    }

    [Fact]
    public void Catalog_TheContentPermissions_AreDelegableToAcademicAdminOnly()
    {
        var content = Permissions.Catalog.Where(entry => entry.Group == PermissionGroups.Content).ToArray();
        Assert.Equal([Permissions.ContentAuthor, Permissions.ContentReview, Permissions.ContentWithdraw, Permissions.ContentPreview], content.Select(entry => entry.Code));
        Assert.All(content, entry => Assert.Equal([LearningPlatform.Domain.Identity.SystemRoles.AcademicAdminId], entry.DelegableTo));
    }

    // ---------------------------------------------------------------- parsing and tokens

    [Theory]
    [InlineData("Class", true)]
    [InlineData("Subtopic", true)]
    [InlineData("class", false)]
    [InlineData(" Class", false)]
    [InlineData("0", false)]
    [InlineData("1", false)]
    [InlineData("Class,Subject", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void TryParseAnchorKind_OnlyExactNames(string? value, bool valid) =>
        Assert.Equal(valid, ContentWorkflowPolicy.TryParseAnchorKind(value, out _));

    [Theory]
    [InlineData("FactualError", true)]
    [InlineData("Other", true)]
    [InlineData("3", false)]
    [InlineData("other", false)]
    [InlineData("Copyright, Other", false)]
    public void TryParseCategory_OnlyExactNames(string value, bool valid) =>
        Assert.Equal(valid, ContentWorkflowPolicy.TryParseCategory(value, out _));

    [Theory]
    [InlineData("123", true)]
    [InlineData("4294967295", true)]
    [InlineData("4294967296", false)]
    [InlineData("-1", false)]
    [InlineData(" 1", false)]
    [InlineData("1e3", false)]
    [InlineData(null, false)]
    public void VersionToken_IsAnUnsigned32BitDecimal(string? value, bool valid) => Assert.Equal(valid, ContentVersionToken.IsValid(value));

    [Fact]
    public void VersionToken_RoundTrips()
    {
        Assert.True(ContentVersionToken.Matches(ContentVersionToken.Format(42), 42));
        Assert.False(ContentVersionToken.Matches("41", 42));
    }

    // ---------------------------------------------------------------- text rules

    [Fact]
    public void Normalize_TrimsAndComposesToNfc_KeepsInnerLineBreaks()
    {
        Assert.Equal("Café", TextNoteText.NormalizeTitle("  Café \t"));
        Assert.Equal("# A\n\n  indented", TextNoteText.NormalizeBody("\n# A\n\n  indented\n\n"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \t\r\n")]
    [InlineData("  ")]
    public void Normalize_BlankIsInvalid(string? value)
    {
        Assert.Null(TextNoteText.NormalizeTitle(value));
        Assert.Null(TextNoteText.NormalizeBody(value));
        Assert.Null(TextNoteText.NormalizeDecisionText(value));
    }

    [Fact]
    public void Normalize_LimitsAreInclusive()
    {
        Assert.NotNull(TextNoteText.NormalizeTitle(new string('a', TextNoteText.TitleMaxLength)));
        Assert.Null(TextNoteText.NormalizeTitle(new string('a', TextNoteText.TitleMaxLength + 1)));
        Assert.NotNull(TextNoteText.NormalizeBody(new string('a', TextNoteText.BodyMaxLength)));
        Assert.Null(TextNoteText.NormalizeBody(new string('a', TextNoteText.BodyMaxLength + 1)));
        Assert.Null(TextNoteText.NormalizeDecisionText(new string('a', TextNoteText.DecisionTextMaxLength + 1)));
    }

    // ---------------------------------------------------------------- validators

    [Fact]
    public async Task CreateValidator_AValidRequest_Passes()
    {
        var result = await CreateValidator().ValidateAsync(new CreateTextNoteRequest("Class", Guid.NewGuid(), [new("bn", "শিরোনাম", "# নোট")]));
        Assert.True(result.IsValid, string.Join(", ", result.Errors));
    }

    public static TheoryData<CreateTextNoteRequest> InvalidCreates => new()
    {
        new CreateTextNoteRequest("0", Guid.NewGuid(), [new("bn", "T", "B")]),
        new CreateTextNoteRequest("Class", Guid.Empty, [new("bn", "T", "B")]),
        new CreateTextNoteRequest("Class", Guid.NewGuid(), []),
        new CreateTextNoteRequest("Class", Guid.NewGuid(), [new("fr", "T", "B")]),
        new CreateTextNoteRequest("Class", Guid.NewGuid(), [new("bn", "T", "B"), new("bn", "T2", "B2")]),
        new CreateTextNoteRequest("Class", Guid.NewGuid(), [new("bn", " ", "B")]),
        new CreateTextNoteRequest("Class", Guid.NewGuid(), [new("bn", "T", new string('x', TextNoteText.BodyMaxLength + 1))]),
        new CreateTextNoteRequest("Class", Guid.NewGuid(), [null!]),
        new CreateTextNoteRequest("Class", Guid.NewGuid(), null!),
    };

    [Theory]
    [MemberData(nameof(InvalidCreates))]
    public async Task CreateValidator_InvalidRequests_Fail(CreateTextNoteRequest request) =>
        Assert.False((await CreateValidator().ValidateAsync(request)).IsValid);

    [Fact]
    public async Task OtherValidators_CheckTokensTextsAndCategories()
    {
        Assert.False((await new WithdrawContentRequestValidator().ValidateAsync(new WithdrawContentRequest("1", "1", "Reason"))).IsValid);
        Assert.False((await new WithdrawContentRequestValidator().ValidateAsync(new WithdrawContentRequest("1", "Other", "  "))).IsValid);
        Assert.True((await new WithdrawContentRequestValidator().ValidateAsync(new WithdrawContentRequest("1", "Copyright", "Licence expired."))).IsValid);
        Assert.False((await new RequestContentRevisionRequestValidator().ValidateAsync(new RequestContentRevisionRequest("x", "Fix"))).IsValid);
        Assert.False((await new RestoreContentRequestValidator().ValidateAsync(new RestoreContentRequest("1", ""))).IsValid);
        Assert.False((await new CreateContentVersionRequestValidator().ValidateAsync(new CreateContentVersionRequest(Guid.Empty, "1"))).IsValid);
        Assert.False((await new ContentItemListRequestValidator().ValidateAsync(new ContentItemListRequest { AnchorKind = "Class", AnchorId = Guid.NewGuid(), PageSize = 101 })).IsValid);
        Assert.False((await new ContentItemListRequestValidator().ValidateAsync(new ContentItemListRequest { AnchorKind = "Class" })).IsValid);
        Assert.True((await new ContentItemListRequestValidator().ValidateAsync(new ContentItemListRequest { AnchorKind = "Topic", AnchorId = Guid.NewGuid() })).IsValid);
    }

    // ---------------------------------------------------------------- codes and audit actions

    [Fact]
    public void ErrorCodesAndAuditActions_AreWellFormed()
    {
        var codes = typeof(ContentErrorCodes).GetFields().Select(field => (string)field.GetValue(null)!).Where(code => code.StartsWith("content.", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(codes);
        // Every code is content.<entity>.<reason>, except the approved OB-7 code content.subscription_required (C.2).
        Assert.Contains(ContentErrorCodes.SubscriptionRequired, codes);
        Assert.All(codes.Where(code => code != ContentErrorCodes.SubscriptionRequired), code => Assert.Matches("^content\\.[a-z_]+\\.[a-z_]+$", code));
        Assert.Equal("content.subscription_required", ContentErrorCodes.SubscriptionRequired);
        Assert.Equal(codes.Length, codes.Distinct().Count());

        var actions = typeof(ContentAuditEvents).GetFields().Select(field => (string)field.GetValue(null)!).Where(value => value.StartsWith("content.", StringComparison.Ordinal)).ToArray();
        Assert.Equal(21, actions.Length); // 11 C0 actions + 2 OB-61 asset actions + 2 C.2 preview actions + 1 L2.1 reorder action + 3 L3.1 video actions + 2 L3.2b-1 playback actions
        Assert.All(actions, action => Assert.True(AuditEvent.IsValidAction(action), action));
    }

    // ---------------------------------------------------------------- L2.1 lesson kinds and order

    [Fact]
    public void TryParseKind_AcceptsExactlyTheElevenNames()
    {
        string[] names = ["Note", "Overview", "LearningObjectives", "Explanation", "Definition", "Formula", "FormulaSheet", "Example", "Application", "CommonMistakes", "StepByStep"];
        Assert.Equal(names, Enum.GetNames<TextNoteKind>());
        Assert.All(names, name => Assert.True(ContentWorkflowPolicy.TryParseKind(name, out _), name));
        foreach (var bad in new[] { null, "", "note", " Note", "0", "1", "Note,Formula", "Poem" })
        {
            Assert.False(ContentWorkflowPolicy.TryParseKind(bad, out _), bad);
        }
    }

    [Fact]
    public void ContentOrderToken_IsDeterministic_OrderAndPositionSensitive_And32LowercaseHex()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var token = ContentOrderToken.Compute([(a, 1), (b, 2)]);

        Assert.Matches("^[0-9a-f]{32}$", token);
        Assert.True(ContentOrderToken.IsValid(token));
        Assert.Equal(token, ContentOrderToken.Compute([(a, 1), (b, 2)]));
        Assert.NotEqual(token, ContentOrderToken.Compute([(b, 1), (a, 2)]));
        Assert.NotEqual(token, ContentOrderToken.Compute([(a, 1), (b, 3)]));
        Assert.NotEqual(token, ContentOrderToken.Compute([(a, 1)]));
        Assert.Matches("^[0-9a-f]{32}$", ContentOrderToken.Compute([]));
        foreach (var bad in new[] { null, "", "123", token.ToUpperInvariant(), token[..31], token + "0", new string('g', 32) })
        {
            Assert.False(ContentOrderToken.IsValid(bad), bad);
        }
    }

    [Fact]
    public async Task ReorderValidator_RequiresOneToTwoHundredDistinctIdsAndAValidToken()
    {
        var validator = new ReorderContentLessonsRequestValidator();
        var token = ContentOrderToken.Compute([]);
        var id = Guid.NewGuid();

        Assert.True((await validator.ValidateAsync(new ReorderContentLessonsRequest([id, Guid.NewGuid()], token))).IsValid);
        Assert.True((await validator.ValidateAsync(new ReorderContentLessonsRequest(Enumerable.Range(0, 200).Select(_ => Guid.NewGuid()).ToArray(), token))).IsValid);
        Assert.False((await validator.ValidateAsync(new ReorderContentLessonsRequest([], token))).IsValid);
        Assert.False((await validator.ValidateAsync(new ReorderContentLessonsRequest(Enumerable.Range(0, 201).Select(_ => Guid.NewGuid()).ToArray(), token))).IsValid);
        Assert.False((await validator.ValidateAsync(new ReorderContentLessonsRequest([id, id], token))).IsValid);
        Assert.False((await validator.ValidateAsync(new ReorderContentLessonsRequest([Guid.Empty], token))).IsValid);
        Assert.False((await validator.ValidateAsync(new ReorderContentLessonsRequest([id], "17"))).IsValid);
        Assert.False((await validator.ValidateAsync(new ReorderContentLessonsRequest(null!, token))).IsValid);
    }

    private static IValidator<CreateTextNoteRequest> CreateValidator() => new CreateTextNoteRequestValidator(new Settings());

    private sealed class Settings : ILocalizationSettingsReader
    {
        public Task<LocalizationSettings> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LocalizationSettings("bn", SupportedLanguages.All));
    }
}

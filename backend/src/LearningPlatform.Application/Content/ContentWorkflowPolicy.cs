using System.Globalization;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content;

/// <summary>
/// The pure rules of C0 content governance (no I/O): the state machine, author/reviewer independence, the read-access
/// rules (C0 §6) and the anchor mapping. The database enforces the same state machine and independence rules again
/// (constraints and triggers), so a bug here or a direct SQL write still cannot break them.
/// </summary>
public static class ContentWorkflowPolicy
{
    private static readonly HashSet<(ContentVersionState From, ContentVersionState To)> Transitions =
    [
        (ContentVersionState.Draft, ContentVersionState.Submitted),
        (ContentVersionState.Draft, ContentVersionState.Archived),
        (ContentVersionState.Submitted, ContentVersionState.Retracted),
        (ContentVersionState.Submitted, ContentVersionState.RevisionRequested),
        (ContentVersionState.Submitted, ContentVersionState.Published),
        (ContentVersionState.Retracted, ContentVersionState.Archived),
        (ContentVersionState.Published, ContentVersionState.Superseded),
        (ContentVersionState.Published, ContentVersionState.Withdrawn),
        (ContentVersionState.Superseded, ContentVersionState.Published),
    ];

    /// <summary>The content permissions; any one of them opens the admin content views (C0 §6; C.2 adds the preview permission).</summary>
    public static readonly IReadOnlyList<string> ContentPermissions =
        [Permissions.ContentAuthor, Permissions.ContentReview, Permissions.ContentWithdraw, Permissions.ContentPreview];

    /// <summary>Whether a version may move from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static bool IsAllowedTransition(ContentVersionState from, ContentVersionState to) => Transitions.Contains((from, to));

    /// <summary>The states that count as an open working version (at most one per item).</summary>
    public static bool IsOpen(ContentVersionState state) => state is ContentVersionState.Draft or ContentVersionState.Submitted;

    /// <summary>
    /// I-11: the actor of a review decision (request revision, approve and publish) or a restore is never the version's
    /// author. No role is exempt: SuperAdmin holds every permission but is still bound by this rule.
    /// </summary>
    public static bool IsIndependent(Guid actorId, Guid authorId) => actorId != Guid.Empty && actorId != authorId;

    /// <summary>Whether the caller holds at least one content permission.</summary>
    public static bool HasAnyContentPermission(IReadOnlyCollection<string>? permissions) =>
        permissions is not null && ContentPermissions.Any(permission => permissions.Contains(permission, StringComparer.Ordinal));

    /// <summary>
    /// The read-access rule for one version (owner-approved C0 §6): a Draft, and a version archived from Draft, only for
    /// its author; a Retracted version (and one archived after retraction) for its author and <c>content.review</c>
    /// holders; Submitted and later versions for every content-permission holder. SuperAdmin sees every version. Class
    /// scope is checked before this.
    /// </summary>
    public static bool CanSee(ContentVersionState state, bool wasSubmitted, Guid authorId, ContentViewer viewer)
    {
        if (viewer.IsSuperAdmin || viewer.UserId == authorId)
        {
            return true;
        }

        return state switch
        {
            ContentVersionState.Draft => false,
            ContentVersionState.Archived when !wasSubmitted => false,
            ContentVersionState.Retracted or ContentVersionState.Archived => viewer.CanReview,
            _ => true,
        };
    }

    /// <summary>The L1 level of an anchor (<c>null</c> for a Class, which is reference data, not an L1 node).</summary>
    public static AcademicNodeKind? NodeKindOf(ContentAnchorKind anchor) => anchor switch
    {
        ContentAnchorKind.Class => null,
        ContentAnchorKind.Subject => AcademicNodeKind.Subject,
        ContentAnchorKind.Chapter => AcademicNodeKind.Chapter,
        ContentAnchorKind.Topic => AcademicNodeKind.Topic,
        _ => AcademicNodeKind.Subtopic,
    };

    /// <summary>L3.1, owner decision D2: a video belongs to a Topic or a Subtopic only (the database checks the same).</summary>
    public static bool AllowsVideo(ContentAnchorKind anchor) => anchor is ContentAnchorKind.Topic or ContentAnchorKind.Subtopic;

    public static bool TryParseAnchorKind(string? value, out ContentAnchorKind kind) =>
        ExactName(value, out kind);

    public static bool TryParseCategory(string? value, out WithdrawalReasonCategory category) =>
        ExactName(value, out category);

    public static bool TryParseContentType(string? value, out ContentType contentType) =>
        ExactName(value, out contentType);

    public static bool TryParseDifficulty(string? value, out QuestionDifficulty difficulty) =>
        ExactName(value, out difficulty);

    /// <summary>L2.1: a lesson kind, by its exact name.</summary>
    public static bool TryParseKind(string? value, out TextNoteKind kind) =>
        ExactName(value, out kind);

    /// <summary>Only an exact member name: no numbers, no case or whitespace variants, no comma-combined names.</summary>
    private static bool ExactName<TEnum>(string? value, out TEnum result) where TEnum : struct, Enum
    {
        result = default;
        return value is not null && Enum.GetNames<TEnum>().Contains(value, StringComparer.Ordinal) && Enum.TryParse(value, ignoreCase: false, out result);
    }
}

/// <summary>Who is reading: the user, whether they are SuperAdmin, and whether they hold <c>content.review</c>.</summary>
public sealed record ContentViewer(Guid UserId, bool IsSuperAdmin, bool CanReview);

/// <summary>
/// L2.1: the opaque token of an anchor's lesson order as one caller sees it: a digest of the ordered (item, position)
/// pairs of the lessons that caller may see. Any reorder, and any lesson added, archived or newly visible, changes it,
/// so a reorder computed from an older list is refused (<c>409 content.order.conflict</c>).
/// </summary>
public static class ContentOrderToken
{
    /// <summary>The most lessons one reorder names.</summary>
    public const int MaxItems = 200;

    public static string Compute(IEnumerable<(Guid ItemId, int SortOrder)> ordered)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        var text = string.Join(';', ordered.Select(entry => string.Create(CultureInfo.InvariantCulture, $"{entry.ItemId:N}:{entry.SortOrder}")));
        var digest = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text));
        return Convert.ToHexStringLower(digest.AsSpan(0, 16));
    }

    public static bool IsValid(string? value) =>
        value is { Length: 32 } && value.All(character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
}

/// <summary>The opaque version strings of the content API: PostgreSQL's <c>xmin</c> as a decimal number.</summary>
public static class ContentVersionToken
{
    public static string Format(uint version) => version.ToString(CultureInfo.InvariantCulture);

    public static bool IsValid(string? value) => uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    public static bool Matches(string? value, uint current) =>
        uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) && parsed == current;
}

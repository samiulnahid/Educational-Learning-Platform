using System.Text.RegularExpressions;
using LearningPlatform.Domain.Common;

namespace LearningPlatform.Domain.Academic;

/// <summary>
/// A curriculum edition (<c>academic.curriculum_editions</c>, L1-B §4). Subjects belong to exactly one edition;
/// chapters, topics and subtopics inherit it through their subject, so content of different editions never mixes.
/// Reference data: written only by reviewed migrations, never through the API.
/// <para>
/// The initial edition is <b>provisional</b> (decision B1): an internal identifier, not an official NCTB edition
/// name. Verified official details (<see cref="OfficialTitle"/>, <see cref="OfficialYear"/>) are recorded later by a
/// reviewed migration that also clears <see cref="IsProvisional"/>; the id and code never change.
/// </para>
/// </summary>
public sealed partial class CurriculumEdition : AuditableEntity
{
    public const int CodeMaxLength = 50;
    public const int LabelMaxLength = 100;
    public const int BoardMaxLength = 20;
    public const int StreamMaxLength = 30;
    public const int StatusMaxLength = 20;
    public const int OfficialTitleMaxLength = 200;
    public const short MinOfficialYear = 2000;
    public const short MaxOfficialYear = 2100;

    /// <summary>The database check on <c>code</c> uses the same pattern.</summary>
    public const string CodePattern = "^[A-Z0-9][A-Z0-9-]{0,49}$";

    /// <summary>The only curriculum board (decision 5).</summary>
    public const string BoardNctb = "NCTB";

    private CurriculumEdition()
    {
    }

    public CurriculumEdition(
        Guid id,
        string code,
        string label,
        string board,
        EditionStream stream,
        string primaryLanguageCode,
        EditionStatus status,
        bool isProvisional,
        string? officialTitle,
        short? officialYear)
        : base(id)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("An edition needs a fixed id.", nameof(id));
        }

        if (!IsValidCode(code))
        {
            throw new ArgumentException("An edition code is upper-case letters, digits and hyphens.", nameof(code));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentException.ThrowIfNullOrWhiteSpace(primaryLanguageCode);
        if (label.Length > LabelMaxLength)
        {
            throw new ArgumentException("The edition label is too long.", nameof(label));
        }

        if (board != BoardNctb)
        {
            throw new ArgumentException("Only NCTB editions exist.", nameof(board));
        }

        if (officialTitle is { Length: > OfficialTitleMaxLength })
        {
            throw new ArgumentException("The official title is too long.", nameof(officialTitle));
        }

        if (officialYear is < MinOfficialYear or > MaxOfficialYear)
        {
            throw new ArgumentOutOfRangeException(nameof(officialYear), officialYear, "The official year is out of range.");
        }

        if (!isProvisional && string.IsNullOrWhiteSpace(officialTitle))
        {
            throw new ArgumentException("A verified (non-provisional) edition needs its official title.", nameof(officialTitle));
        }

        Code = code;
        Label = label;
        Board = board;
        Stream = stream;
        PrimaryLanguageCode = primaryLanguageCode;
        Status = status;
        IsProvisional = isProvisional;
        OfficialTitle = officialTitle;
        OfficialYear = officialYear;
    }

    /// <summary>Stable internal identifier, e.g. <c>NCTB-BN-INITIAL</c>.</summary>
    public string Code { get; private set; } = null!;

    /// <summary>Technical English label for the data; the interface shows a translated label keyed by code.</summary>
    public string Label { get; private set; } = null!;

    public string Board { get; private set; } = null!;

    public EditionStream Stream { get; private set; }

    /// <summary>The language the edition's content is authored in (<c>bn</c> for the Bangla Version).</summary>
    public string PrimaryLanguageCode { get; private set; } = null!;

    public EditionStatus Status { get; private set; }

    /// <summary>True until the verified official edition details are recorded.</summary>
    public bool IsProvisional { get; private set; }

    public string? OfficialTitle { get; private set; }

    public short? OfficialYear { get; private set; }

    /// <summary>Whether new academic structure may be written under this edition.</summary>
    public bool IsActive => Status == EditionStatus.Active;

    public static bool IsValidCode(string? code) => code is not null && CodeRegex().IsMatch(code);

    [GeneratedRegex(CodePattern)]
    private static partial Regex CodeRegex();
}

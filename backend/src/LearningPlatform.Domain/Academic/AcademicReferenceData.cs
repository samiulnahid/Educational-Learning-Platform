namespace LearningPlatform.Domain.Academic;

/// <summary>
/// The fixed academic reference data (L1-B §3, §16): one source for the migration seed, the code and the tests.
/// Fixed-id ranges: roles <c>…0001</c>–<c>…0004</c>, permissions <c>…0101</c>–<c>…0110</c>, classes
/// <c>…1005</c>–<c>…1012</c> (the grade is in the id), editions from <c>…2001</c>.
/// </summary>
public static class AcademicReferenceData
{
    /// <summary>The fixed creation time of the seeded edition (a constant, so the model never drifts).</summary>
    public static readonly DateTimeOffset SeededAt = new(2026, 11, 13, 0, 0, 0, TimeSpan.Zero);

    public static readonly Guid InitialEditionId = new("00000000-0000-7000-8000-000000002001");

    /// <summary>Internal provisional identifier (decision B1); NOT an official NCTB edition name.</summary>
    public const string InitialEditionCode = "NCTB-BN-INITIAL";

    /// <summary>Internal provisional label (decision B1); no official curriculum year or textbook edition is implied.</summary>
    public const string InitialEditionLabel = "NCTB Bangla Version — Initial Edition";

    /// <summary>The primary content language of the Bangla Version (<c>platform.languages</c> code).</summary>
    public const string BanglaVersionPrimaryLanguage = "bn";

    /// <summary>The eight fixed classes, in grade order.</summary>
    public static IReadOnlyList<Class> Classes { get; } =
    [
        new(new Guid("00000000-0000-7000-8000-000000001005"), 5),
        new(new Guid("00000000-0000-7000-8000-000000001006"), 6),
        new(new Guid("00000000-0000-7000-8000-000000001007"), 7),
        new(new Guid("00000000-0000-7000-8000-000000001008"), 8),
        new(new Guid("00000000-0000-7000-8000-000000001009"), 9),
        new(new Guid("00000000-0000-7000-8000-000000001010"), 10),
        new(new Guid("00000000-0000-7000-8000-000000001011"), 11),
        new(new Guid("00000000-0000-7000-8000-000000001012"), 12),
    ];

    /// <summary>The single seeded edition: NCTB Bangla Version, provisional, active, primary language Bangla.</summary>
    public static CurriculumEdition InitialEdition { get; } = new(
        InitialEditionId,
        InitialEditionCode,
        InitialEditionLabel,
        CurriculumEdition.BoardNctb,
        EditionStream.BanglaVersion,
        BanglaVersionPrimaryLanguage,
        EditionStatus.Active,
        isProvisional: true,
        officialTitle: null,
        officialYear: null);

    /// <summary>The fixed id of the class with <paramref name="grade"/>.</summary>
    public static Guid ClassId(int grade) =>
        Classes.SingleOrDefault(candidate => candidate.Grade == grade)?.Id
        ?? throw new ArgumentOutOfRangeException(nameof(grade), grade, "Only classes 5 to 12 exist.");
}

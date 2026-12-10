namespace LearningPlatform.Application.Content.Assets.Objects;

/// <summary>
/// The enforced time budgets of the two operations that store objects (OB-61, owner decision 2026-12-10). Each stage has
/// its own limit, enforced by its own token (and, for streams, by abandoning a stalled read); the operation deadline is
/// the sum of the stage limits plus slack, a backstop that fires only if a stage limit fails. The reservation of each
/// object expires at the operation deadline (the database refuses to attach it afterwards), so these values decide
/// which slow operations succeed, never whether an attachment is safe.
/// <list type="bullet">
/// <item><b>Upload</b> (45 minutes): check 60 s, reservation 15 s, receiving and staging the body 30 min (25 MiB needs
/// about 14.2 KiB/s), the storage write with its retries and read-back (<see cref="StorageWrite"/> +
/// <see cref="ReadBack"/>, enforced by the store), attachment 120 s: 40 min 15 s, plus 4 min 45 s of slack.</item>
/// <item><b>Version copy</b> (3 h 30 min): check 60 s; per file (at most 20, strictly one after another, each read
/// completely before it is written): reservation 15 s, opening and reading the source 150 s (25 MiB at 256 KiB/s takes
/// 100 s), the storage write 360 s, the read-back 60 s; commit 120 s: 198 minutes, plus 12 minutes of slack.</item>
/// </list>
/// </summary>
public static class ContentOperationBudget
{
    public static readonly TimeSpan Upload = TimeSpan.FromMinutes(45);

    public static readonly TimeSpan Copy = TimeSpan.FromMinutes(210);

    /// <summary>The locked check before an upload reads any byte.</summary>
    public static readonly TimeSpan UploadCheck = TimeSpan.FromSeconds(60);

    /// <summary>The first locked transaction of a version copy (checks and reads the source's files).</summary>
    public static readonly TimeSpan CopyCheck = TimeSpan.FromSeconds(60);

    /// <summary>One reservation (one statement, its own transaction).</summary>
    public static readonly TimeSpan Reservation = TimeSpan.FromSeconds(15);

    /// <summary>Receiving and staging an upload's body.</summary>
    public static readonly TimeSpan UploadBody = TimeSpan.FromMinutes(30);

    /// <summary>Opening one source object of a copy and reading it completely.</summary>
    public static readonly TimeSpan CopySource = TimeSpan.FromSeconds(150);

    /// <summary>One storage write with the client's retries and backoff (enforced by the store).</summary>
    public static readonly TimeSpan StorageWrite = TimeSpan.FromSeconds(360);

    /// <summary>The read-back after an ambiguous write failure (enforced by the store).</summary>
    public static readonly TimeSpan ReadBack = TimeSpan.FromSeconds(60);

    /// <summary>The transaction that inserts the rows and attaches their objects.</summary>
    public static readonly TimeSpan Attach = TimeSpan.FromSeconds(120);

    /// <summary>One cleanup delete after a refused or failed operation (never creates anything).</summary>
    public static readonly TimeSpan QuietDelete = TimeSpan.FromSeconds(10);

    /// <summary>The longest reservation the database accepts (<c>content.reserve_asset_object</c>).</summary>
    public static readonly TimeSpan MaxReservationLifetime = TimeSpan.FromHours(4);

    /// <summary>The sum of the upload's stage limits.</summary>
    public static TimeSpan UploadStages => UploadCheck + Reservation + UploadBody + StorageWrite + ReadBack + Attach;

    /// <summary>The sum of the copy's stage limits for <paramref name="files"/> files.</summary>
    public static TimeSpan CopyStages(int files) => CopyCheck + (files * (Reservation + CopySource + StorageWrite + ReadBack)) + Attach;

    /// <summary>Each deadline covers its stages and fits a reservation; throws otherwise.</summary>
    public static void Validate()
    {
        if (Upload < UploadStages || Copy < CopyStages(ContentAssetFiles.MaxPerVersion) || Copy > MaxReservationLifetime || Upload > MaxReservationLifetime)
        {
            throw new InvalidOperationException("The content operation budget is inconsistent.");
        }
    }
}

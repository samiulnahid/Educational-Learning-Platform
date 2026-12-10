namespace LearningPlatform.Application.Content.Assets.Objects;

/// <summary>
/// The API's side of the OB-61 object tracking (Decision I3: purpose-built, implemented with database functions only).
/// Attaching and releasing are not here: the database does both in the transaction that inserts or deletes an asset row.
/// </summary>
public interface IContentAssetObjects
{
    /// <summary>
    /// Reserves a new key before its object is written, in its own committed statement (never inside a transaction).
    /// The reservation expires after <paramref name="lifetime"/> (more than zero, at most
    /// <see cref="ContentOperationBudget.MaxReservationLifetime"/>); the database then refuses to attach it.
    /// </summary>
    Task ReserveAsync(string storageKey, TimeSpan lifetime, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks a reserved key whose store reported DIFFERENT content as quarantined: never deleted automatically. Bounded
    /// by its own short timeout; <c>false</c> (logged) when it could not be recorded.
    /// </summary>
    Task<bool> TryQuarantineAsync(string storageKey);

    /// <summary>
    /// OB-61 review fix M1: the upload under a reserved key was refused BEFORE the store was called, so no object can
    /// exist; the reservation becomes a tombstone at once (still deleted once more after the retention, then forgotten).
    /// Never call it once the store's write has started. Bounded by its own short timeout; <c>false</c> (logged) when it
    /// could not be recorded, in which case the cleanup handles the expired reservation as usual.
    /// </summary>
    Task<bool> TryRetireUnwrittenAsync(string storageKey);

    /// <summary>
    /// After the object of a removed file was deleted right after the commit: keeps a tombstone (the cleanup deletes it
    /// once more after the retention, then forgets it). Bounded by its own short timeout; <c>false</c> when it could not
    /// be recorded, in which case the cleanup deletes the object later.
    /// </summary>
    Task<bool> TryCompleteReleaseAsync(string storageKey);
}

/// <summary>Reservations within an operation's deadline.</summary>
public static class ContentAssetReservations
{
    /// <summary>
    /// Reserves <paramref name="storageKey"/> until the operation's deadline: the lifetime is the time left, measured
    /// before the statement, so the database expiry (its clock when it inserts, plus the lifetime) is never earlier than
    /// the deadline. Throws <see cref="OperationCanceledException"/> when no time is left; the statement has its own
    /// stage limit (<see cref="ContentOperationBudget.Reservation"/>).
    /// </summary>
    public static async Task ReserveWithinAsync(this IContentAssetObjects objects, string storageKey, ContentOperationDeadline operation)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(operation);
        operation.Token.ThrowIfCancellationRequested();
        var lifetime = operation.Remaining;
        if (lifetime <= TimeSpan.Zero)
        {
            throw new OperationCanceledException(operation.Token);
        }

        using var stage = operation.Stage(ContentOperationBudget.Reservation);
        await objects.ReserveAsync(storageKey, lifetime, stage.Token);
    }
}

/// <summary>
/// The database refused to attach an object (OB-61): its reservation expired (the operation took longer than its
/// deadline) or does not exist. The transaction is rolled back; the object stays tracked and is cleaned up.
/// </summary>
public sealed class ContentAssetReservationExpiredException()
    : Exception("The stored object's reservation expired before it could be attached.");

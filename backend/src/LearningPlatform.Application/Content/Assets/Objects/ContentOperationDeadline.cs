namespace LearningPlatform.Application.Content.Assets.Objects;

/// <summary>
/// The enforced deadline of one upload or version copy (OB-61; <see cref="ContentOperationBudget"/>): <see cref="Token"/>
/// ends the whole operation (the caller's cancellation or the deadline), and <see cref="Stage"/> gives a token that ends
/// one stage earlier. <see cref="Remaining"/> is the reservation lifetime: measured just before a reservation, so the
/// database expiry (its clock plus this duration) is never earlier, in real time, than the moment the operation stops.
/// </summary>
public sealed class ContentOperationDeadline : IDisposable
{
    private readonly TimeProvider _time;
    private readonly TimeSpan _budget;
    private readonly long _started;
    private readonly CancellationTokenSource _deadline;
    private readonly CancellationTokenSource _operation;

    public ContentOperationDeadline(TimeSpan budget, TimeProvider time, CancellationToken caller)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(budget, TimeSpan.Zero);
        _time = time;
        _budget = budget;
        CallerToken = caller;
        _started = time.GetTimestamp();
        _deadline = new CancellationTokenSource(budget, time);
        _operation = CancellationTokenSource.CreateLinkedTokenSource(caller, _deadline.Token);
    }

    /// <summary>The caller's own token (for work after the operation, such as reading the result).</summary>
    public CancellationToken CallerToken { get; }

    /// <summary>Cancelled by the caller or at the deadline.</summary>
    public CancellationToken Token => _operation.Token;

    /// <summary>The time left (zero at or after the deadline).</summary>
    public TimeSpan Remaining
    {
        get
        {
            var left = _budget - _time.GetElapsedTime(_started);
            return left > TimeSpan.Zero ? left : TimeSpan.Zero;
        }
    }

    /// <summary>A token for one stage: cancelled at the stage limit, at the deadline or by the caller. Dispose it after the stage.</summary>
    public ContentOperationStage Stage(TimeSpan limit) => new(limit, _time, Token);

    public void Dispose()
    {
        _operation.Dispose();
        _deadline.Dispose();
    }
}

/// <summary>One stage of a <see cref="ContentOperationDeadline"/>.</summary>
public sealed class ContentOperationStage : IDisposable
{
    private readonly CancellationTokenSource _limit;
    private readonly CancellationTokenSource _stage;

    internal ContentOperationStage(TimeSpan limit, TimeProvider time, CancellationToken operation)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(limit, TimeSpan.Zero);
        _limit = new CancellationTokenSource(limit, time);
        _stage = CancellationTokenSource.CreateLinkedTokenSource(operation, _limit.Token);
    }

    public CancellationToken Token => _stage.Token;

    public void Dispose()
    {
        _stage.Dispose();
        _limit.Dispose();
    }
}

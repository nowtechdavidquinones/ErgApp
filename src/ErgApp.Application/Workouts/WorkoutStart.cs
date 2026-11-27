namespace ErgApp.Application.Workouts;

/// <summary>
/// When the workout clock starts: at the end of the countdown, or at the athlete's first stroke if that comes first.
/// The time cap and the stored start count from it.
/// </summary>
public sealed class WorkoutStart
{
    private readonly TaskCompletionSource<DateTimeOffset> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool HasStarted => _started.Task.IsCompleted;

    /// <summary>Starts the clock at that moment; only the first call counts. True when it was this call that started it.</summary>
    public bool Go(DateTimeOffset at) => _started.TrySetResult(at);

    internal Task<DateTimeOffset> WaitAsync(CancellationToken cancellationToken) => _started.Task.WaitAsync(cancellationToken);
}

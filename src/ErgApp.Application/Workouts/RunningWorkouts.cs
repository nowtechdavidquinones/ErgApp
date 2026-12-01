namespace ErgApp.Application.Workouts;

/// <summary>
/// Whether a workout is being done right now. While one is, nothing is sent to the server: the network never competes
/// with the monitors, and what is kept of the workout along the way (a safety copy) never goes up half done.
/// </summary>
public sealed class RunningWorkouts
{
    private int _active;

    public bool Any => Volatile.Read(ref _active) > 0;

    /// <summary>Marks a workout as running until the returned handle is disposed.</summary>
    public IDisposable Start()
    {
        Interlocked.Increment(ref _active);
        return new Running(this);
    }

    private sealed class Running(RunningWorkouts owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                Interlocked.Decrement(ref owner._active);
            }
        }
    }
}

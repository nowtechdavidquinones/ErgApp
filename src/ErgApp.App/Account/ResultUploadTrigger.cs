using ErgApp.Application.Cloud;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Results;

using Microsoft.Extensions.Logging;

namespace ErgApp.App.Account;

/// <summary>Asks for the phone's results to be sent; nothing waits for it.</summary>
public interface IResultUploadTrigger
{
    void Kick();
}

/// <summary>
/// Sends results in the background: when a workout is saved, when the network comes back, when the account changes,
/// when the app comes back to the front, and every quarter of an hour while it is open. One round at a time; asking
/// during a round asks for one more afterwards. Nothing here can stop or slow a workout.
/// </summary>
public sealed partial class ResultUploadTrigger : IResultUploadTrigger, IDisposable
{
    private static readonly TimeSpan s_every = TimeSpan.FromMinutes(15);

    private readonly ResultSync _sync;
    private readonly ILogger<ResultUploadTrigger> _logger;
    private readonly Timer _timer;
    private int _state; // 0 idle, 1 running, 2 running and asked again

    public ResultUploadTrigger(ResultSync sync, CloudConnection cloud, IConnectivity connectivity, ILogger<ResultUploadTrigger> logger)
    {
        ArgumentNullException.ThrowIfNull(cloud);
        ArgumentNullException.ThrowIfNull(connectivity);
        _sync = sync;
        _logger = logger;
        cloud.SessionChanged += (_, _) => Kick();
        connectivity.ConnectivityChanged += (_, change) =>
        {
            if (change.NetworkAccess == NetworkAccess.Internet)
            {
                Kick();
            }
        };
        _timer = new Timer(_ => Kick(), null, s_every, s_every);
    }

    /// <summary>The last round's report, for the account screen.</summary>
    public SyncReport? LastReport { get; private set; }

    public event EventHandler? Reported;

    public void Kick()
    {
        if (Interlocked.CompareExchange(ref _state, 1, 0) != 0)
        {
            Interlocked.Exchange(ref _state, 2);
            return;
        }

        _ = Task.Run(RunAsync);
    }

    /// <summary>A round now, waited for (the account screen's «Send now»).</summary>
    public async Task<SyncReport> SyncNowAsync(CancellationToken cancellationToken)
    {
        SyncReport report = await _sync.SyncAsync(cancellationToken);
        Publish(report);
        return report;
    }

    public void Dispose() => _timer.Dispose();

    private async Task RunAsync()
    {
        do
        {
            Interlocked.Exchange(ref _state, 1);
            try
            {
                Publish(await _sync.SyncAsync(CancellationToken.None));
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                LogRoundFailed(_logger, exception);
            }
        }
        while (Interlocked.CompareExchange(ref _state, 0, 1) == 2);
    }

    private void Publish(SyncReport report)
    {
        LastReport = report;
        Reported?.Invoke(this, EventArgs.Empty);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A round of sending results failed; it is tried again later.")]
    private static partial void LogRoundFailed(ILogger logger, Exception exception);
}

/// <summary>The phone's workouts; saving one also asks for it to be sent.</summary>
public sealed class UploadingCompletedWorkoutRepository(ICompletedWorkoutRepository inner, IResultUploadTrigger trigger) : ICompletedWorkoutRepository
{
    public async Task SaveAsync(CompletedWorkout workout, CancellationToken cancellationToken)
    {
        await inner.SaveAsync(workout, cancellationToken);
        trigger.Kick();
    }

    public Task<CompletedWorkout?> FindAsync(CompletedWorkoutId id, CancellationToken cancellationToken) => inner.FindAsync(id, cancellationToken);

    public Task<IReadOnlyList<CompletedWorkout>> ListAsync(CancellationToken cancellationToken) => inner.ListAsync(cancellationToken);

    public Task DeleteAsync(CompletedWorkoutId id, CancellationToken cancellationToken) => inner.DeleteAsync(id, cancellationToken);
}

/// <summary>The photos of manual results, in the app's folder.</summary>
public sealed class FileResultPhotoFiles(IFileSystem fileSystem) : IResultPhotoFiles
{
    public Stream? Open(string fileName)
    {
        string path = ManualEntry.ManualResultViewModel.PhotoPathOf(fileSystem, Path.GetFileName(fileName));
        return File.Exists(path) ? File.OpenRead(path) : null;
    }
}

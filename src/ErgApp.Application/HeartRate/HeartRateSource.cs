using Microsoft.Extensions.Logging;

namespace ErgApp.Application.HeartRate;

/// <summary>A heart rate strap or a watch that broadcasts it (many Garmin, Polar, Coros, Suunto), found nearby.</summary>
public sealed record HeartRateDevice(string Id, string Name);

/// <summary>A live link to a strap or watch: readings arrive until it is disposed or lost.</summary>
public interface IHeartRateLink : IAsyncDisposable
{
    /// <summary>Completes when the strap or watch goes out of reach (the athlete went for a run) or is switched off.</summary>
    Task Lost { get; }
}

/// <summary>Bluetooth heart rate monitors: the standard Heart Rate service every strap and broadcasting watch speaks.</summary>
public interface IHeartRateMonitors
{
    IAsyncEnumerable<HeartRateDevice> ScanAsync(CancellationToken cancellationToken);

    /// <summary>Connects and reports each beat-per-minute reading until the link is disposed or lost.</summary>
    Task<IHeartRateLink> ConnectAsync(string deviceId, IProgress<int> heartRates, CancellationToken cancellationToken);
}

/// <summary>
/// The heart rate from the athlete's own strap or watch, for when the monitor has none: the latest reading while it is
/// fresh (a few seconds), nothing otherwise. Once asked to connect it keeps the link up on its own: when the athlete
/// goes out of reach (a run outside with the phone left in) it tries again every few seconds and picks the readings
/// back up as soon as they return, until it is told to disconnect. A lost strap never stops a workout.
/// </summary>
public sealed partial class HeartRateSource(IHeartRateMonitors monitors, TimeProvider timeProvider, ILogger<HeartRateSource> logger) : IProgress<int>, IAsyncDisposable
{
    private static readonly TimeSpan s_fresh = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan s_connectFor = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan s_retryAfter = TimeSpan.FromSeconds(5);

    private readonly Lock _lock = new();
    private IHeartRateLink? _link;
    private CancellationTokenSource? _keeping;
    private Task _keeper = Task.CompletedTask;
    private int? _latest;
    private DateTimeOffset _latestAt;

    public bool IsConnected
    {
        get
        {
            lock (_lock)
            {
                return _link is not null;
            }
        }
    }

    /// <summary>The latest reading, when it arrived in the last few seconds.</summary>
    public int? Current
    {
        get
        {
            lock (_lock)
            {
                return _latest is int beats && timeProvider.GetUtcNow() - _latestAt <= s_fresh ? beats : null;
            }
        }
    }

    public void Report(int value)
    {
        if (value is < 25 or > 250)
        {
            return;
        }

        lock (_lock)
        {
            _latest = value;
            _latestAt = timeProvider.GetUtcNow();
        }
    }

    /// <summary>
    /// Connects to that strap or watch and keeps it connected until <see cref="DisconnectAsync"/>; false (and logged)
    /// when the first try cannot reach it in a few seconds, though it goes on trying in the background.
    /// </summary>
    public async Task<bool> ConnectAsync(string deviceId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceId);
        await DisconnectAsync();
        IHeartRateLink? first = await TryConnectAsync(deviceId, cancellationToken);
        if (first is null)
        {
            LogNotConnected();
        }

        CancellationTokenSource keeping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lock (_lock)
        {
            _link = first;
            _keeping = keeping;
            _keeper = KeepConnectedAsync(deviceId, first, keeping.Token);
        }

        return first is not null;
    }

    public async Task DisconnectAsync()
    {
        CancellationTokenSource? keeping;
        Task keeper;
        lock (_lock)
        {
            keeping = _keeping;
            keeper = _keeper;
            _keeping = null;
            _keeper = Task.CompletedTask;
        }

        if (keeping is not null)
        {
            await keeping.CancelAsync();
            await keeper.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            keeping.Dispose();
        }

        IHeartRateLink? link;
        lock (_lock)
        {
            link = _link;
            _link = null;
            _latest = null;
        }

        await CloseAsync(link);
    }

    public ValueTask DisposeAsync() => new(DisconnectAsync());

    /// <summary>Waits for the link to drop, then tries again every few seconds until it is back or it is told to stop.</summary>
    private async Task KeepConnectedAsync(string deviceId, IHeartRateLink? link, CancellationToken stop)
    {
        try
        {
            while (true)
            {
                if (link is not null)
                {
                    await link.Lost.WaitAsync(stop);
                    LogLost();
                    lock (_lock)
                    {
                        _link = null;
                    }

                    await CloseAsync(link);
                }

                await Task.Delay(s_retryAfter, timeProvider, stop);
                link = await TryConnectAsync(deviceId, stop);
                if (link is not null)
                {
                    lock (_lock)
                    {
                        _link = link;
                    }

                    LogBack();
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Told to disconnect: whatever link is up is closed by DisconnectAsync.
        }
    }

    /// <summary>One try of a few seconds; nothing when the strap or watch is not within reach.</summary>
    private async Task<IHeartRateLink?> TryConnectAsync(string deviceId, CancellationToken cancellationToken)
    {
        using CancellationTokenSource timeout = new(s_connectFor, timeProvider);
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            return await monitors.ConnectAsync(deviceId, this, limit.Token);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException && !cancellationToken.IsCancellationRequested)
        {
            LogTryFailed(exception);
            return null;
        }
    }

    private async Task CloseAsync(IHeartRateLink? link)
    {
        if (link is null)
        {
            return;
        }

        try
        {
            await link.DisposeAsync();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogNotDisconnected(exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The heart rate monitor could not be connected; the workout goes on and it keeps trying.")]
    private partial void LogNotConnected();

    [LoggerMessage(Level = LogLevel.Debug, Message = "A try to reach the heart rate monitor failed.")]
    private partial void LogTryFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "The heart rate monitor went out of reach; trying again every few seconds.")]
    private partial void LogLost();

    [LoggerMessage(Level = LogLevel.Information, Message = "The heart rate monitor is back.")]
    private partial void LogBack();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The heart rate monitor did not disconnect cleanly ({Reason}).")]
    private partial void LogNotDisconnected(string reason);
}

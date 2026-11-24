using ErgApp.Application.Ergs;

namespace ErgApp.Application.Workouts;

internal sealed class ErgSampleReporter : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Task[] _readers;

    private ErgSampleReporter(IEnumerable<IErgConnection> connections, IProgress<ErgLiveSample> samples)
    {
        _readers = [.. connections.Select(connection => ForwardAsync(connection, samples, _stop.Token))];
    }

    public static IAsyncDisposable Start(IEnumerable<IErgConnection> connections, IProgress<ErgLiveSample>? samples)
    {
        ArgumentNullException.ThrowIfNull(connections);
        return samples is null ? NothingToStop.Instance : new ErgSampleReporter(connections, samples);
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        await Task.WhenAll(_readers);
        _stop.Dispose();
    }

    private static async Task ForwardAsync(IErgConnection connection, IProgress<ErgLiveSample> samples, CancellationToken stop)
    {
        try
        {
            await foreach (ErgSample sample in connection.ReadSamplesAsync(stop))
            {
                samples.Report(new ErgLiveSample(connection.Machine, connection.SerialNumber, sample));
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
        catch (ErgConnectionLostException)
        {
        }
    }

    private sealed class NothingToStop : IAsyncDisposable
    {
        public static readonly NothingToStop Instance = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

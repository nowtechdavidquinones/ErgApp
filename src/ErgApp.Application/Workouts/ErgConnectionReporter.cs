using ErgApp.Application.Ergs;

namespace ErgApp.Application.Workouts;

internal sealed class ErgConnectionReporter : IDisposable
{
    private readonly IReadOnlyList<IErgConnection> _connections;
    private readonly IProgress<ErgConnectionChange>? _changes;
    private readonly IProgress<ErgReadinessChange>? _readiness;

    private ErgConnectionReporter(IReadOnlyList<IErgConnection> connections, IProgress<ErgConnectionChange>? changes, IProgress<ErgReadinessChange>? readiness)
    {
        _connections = connections;
        _changes = changes;
        _readiness = readiness;
        foreach (IErgConnection connection in _connections)
        {
            connection.StateChanged += OnStateChanged;
            connection.ReadinessChanged += OnReadinessChanged;
        }
    }

    public static IDisposable Start(IEnumerable<IErgConnection> connections, IProgress<ErgConnectionChange>? changes, IProgress<ErgReadinessChange>? readiness = null)
    {
        ArgumentNullException.ThrowIfNull(connections);
        return changes is null && readiness is null ? NothingToStop.Instance : new ErgConnectionReporter([.. connections], changes, readiness);
    }

    public void Dispose()
    {
        foreach (IErgConnection connection in _connections)
        {
            connection.StateChanged -= OnStateChanged;
            connection.ReadinessChanged -= OnReadinessChanged;
        }
    }

    private void OnStateChanged(object? sender, ErgConnectionState state)
    {
        if (sender is IErgConnection connection)
        {
            _changes?.Report(new ErgConnectionChange(connection.Machine, connection.SerialNumber, state));
        }
    }

    private void OnReadinessChanged(object? sender, ErgReadiness readiness)
    {
        if (sender is IErgConnection connection)
        {
            _readiness?.Report(new ErgReadinessChange(connection.Machine, connection.SerialNumber, readiness));
        }
    }

    private sealed class NothingToStop : IDisposable
    {
        public static readonly NothingToStop Instance = new();

        public void Dispose()
        {
        }
    }
}

using ErgApp.Application.Ergs;

namespace ErgApp.Application.Workouts;

internal sealed class ErgConnectionReporter : IDisposable
{
    private readonly IReadOnlyList<IErgConnection> _connections;
    private readonly IProgress<ErgConnectionChange> _changes;

    private ErgConnectionReporter(IReadOnlyList<IErgConnection> connections, IProgress<ErgConnectionChange> changes)
    {
        _connections = connections;
        _changes = changes;
        foreach (IErgConnection connection in _connections)
        {
            connection.StateChanged += OnStateChanged;
        }
    }

    public static IDisposable Start(IEnumerable<IErgConnection> connections, IProgress<ErgConnectionChange>? changes)
    {
        ArgumentNullException.ThrowIfNull(connections);
        return changes is null ? NothingToStop.Instance : new ErgConnectionReporter([.. connections], changes);
    }

    public void Dispose()
    {
        foreach (IErgConnection connection in _connections)
        {
            connection.StateChanged -= OnStateChanged;
        }
    }

    private void OnStateChanged(object? sender, ErgConnectionState state)
    {
        if (sender is IErgConnection connection)
        {
            _changes.Report(new ErgConnectionChange(connection.Machine, connection.SerialNumber, state));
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

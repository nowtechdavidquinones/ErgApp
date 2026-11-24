using System.Collections.Immutable;

using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;

using Microsoft.Extensions.Logging;

namespace ErgApp.Application.Workouts;

public sealed partial class ConnectedErgs : IAsyncDisposable
{
    private readonly ImmutableArray<IErgConnection> _connections;
    private readonly ILogger _logger;
    private bool _isDisposed;

    public ConnectedErgs(IEnumerable<IErgConnection> connections, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(connections);
        ArgumentNullException.ThrowIfNull(logger);

        ImmutableArray<IErgConnection> openConnections = [.. connections];
        if (openConnections.Any(connection => connection is null))
        {
            throw new ArgumentException("The connections cannot contain empty entries.", nameof(connections));
        }

        _connections = openConnections;
        _logger = logger;
    }

    public IReadOnlyList<IErgConnection> Connections
    {
        get
        {
            ObjectDisposedException.ThrowIf(_isDisposed, this);
            return _connections;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        foreach (IErgConnection connection in _connections)
        {
            await CloseAsync(connection);
        }
    }

    private async ValueTask CloseAsync(IErgConnection connection)
    {
        try
        {
            await connection.DisposeAsync();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            LogCloseFailed(_logger, connection.Machine, connection.SerialNumber, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not close the connection with {Machine} {SerialNumber}.")]
    private static partial void LogCloseFailed(ILogger logger, MachineType machine, string serialNumber, Exception exception);
}

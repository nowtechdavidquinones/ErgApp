using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;

namespace ErgApp.Application.Tests.Fakes;

internal sealed class FakeErgConnector : IErgConnector
{
    private readonly Dictionary<string, Queue<Func<IErgConnection>>> _outcomesByDevice = [];
    private readonly Dictionary<string, int> _attemptsByDevice = [];

    public void WillConnect(DiscoveredErg erg, IErgConnection connection)
    {
        Outcomes(erg).Enqueue(() => connection);
    }

    public void WillFail(DiscoveredErg erg, Exception failure)
    {
        Outcomes(erg).Enqueue(() => throw failure);
    }

    public void WillBeCancelledWhileConnecting(DiscoveredErg erg, CancellationTokenSource cancellation)
    {
        Outcomes(erg).Enqueue(() =>
        {
            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        });
    }

    public int AttemptsFor(DiscoveredErg erg)
    {
        return _attemptsByDevice.GetValueOrDefault(erg.DeviceId);
    }

    public Task<IErgConnection> ConnectAsync(DiscoveredErg erg, MachineType? expectedMachine, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _attemptsByDevice[erg.DeviceId] = AttemptsFor(erg) + 1;
        if (!_outcomesByDevice.TryGetValue(erg.DeviceId, out Queue<Func<IErgConnection>>? outcomes) || !outcomes.TryDequeue(out Func<IErgConnection>? outcome))
        {
            throw new InvalidOperationException($"No scripted connection outcome for {erg.DeviceId}.");
        }

        try
        {
            return Task.FromResult(outcome());
        }
        catch (Exception failure) when (failure is not InvalidOperationException)
        {
            return Task.FromException<IErgConnection>(failure);
        }
    }

    private Queue<Func<IErgConnection>> Outcomes(DiscoveredErg erg)
    {
        if (!_outcomesByDevice.TryGetValue(erg.DeviceId, out Queue<Func<IErgConnection>>? outcomes))
        {
            outcomes = new Queue<Func<IErgConnection>>();
            _outcomesByDevice[erg.DeviceId] = outcomes;
        }

        return outcomes;
    }
}

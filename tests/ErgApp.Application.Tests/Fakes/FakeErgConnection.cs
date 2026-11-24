using System.Runtime.CompilerServices;

using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Tests.Fakes;

internal sealed class FakeErgConnection(MachineType machine, string serialNumber = "430000001") : IErgConnection
{
    private readonly List<SegmentTarget> _programmedTargets = [];

    public string SerialNumber { get; } = serialNumber;

    public MachineType Machine { get; } = machine;

    public ErgConnectionState State { get; private set; } = ErgConnectionState.Connected;

    public IReadOnlyList<SegmentTarget> ProgrammedTargets => _programmedTargets;

    public bool IsDisposed { get; private set; }

    public event EventHandler<ErgConnectionState>? StateChanged;

    public Task ProgramSegmentAsync(SegmentTarget target, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _programmedTargets.Add(target);
        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<ErgSample> ReadSamplesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        yield break;
    }

    public Task<SegmentMeasurement> WaitForSegmentMeasurementAsync(CancellationToken cancellationToken)
    {
        throw new NotSupportedException("Not needed yet.");
    }

    public ValueTask DisposeAsync()
    {
        IsDisposed = true;
        ChangeState(ErgConnectionState.Disconnected);
        return ValueTask.CompletedTask;
    }

    private void ChangeState(ErgConnectionState state)
    {
        State = state;
        StateChanged?.Invoke(this, state);
    }
}

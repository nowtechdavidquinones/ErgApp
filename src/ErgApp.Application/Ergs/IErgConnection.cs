using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Ergs;

public interface IErgConnection : IErgConnectionStatus, IAsyncDisposable
{
    string SerialNumber { get; }

    MachineType Machine { get; }

    ErgReadiness Readiness { get; }

    event EventHandler<ErgReadiness>? ReadinessChanged;

    Task ProgramSegmentAsync(SegmentTarget target, CancellationToken cancellationToken);

    IAsyncEnumerable<ErgSample> ReadSamplesAsync(CancellationToken cancellationToken);

    Task<SegmentMeasurement> WaitForSegmentMeasurementAsync(CancellationToken cancellationToken);

    Task<SegmentMeasurement?> TerminateSegmentAsync(CancellationToken cancellationToken);

    /// <summary>Ends whatever is on the monitor and takes it back to its main screen, at the very end of a workout.</summary>
    Task LeaveAsync(CancellationToken cancellationToken);
}

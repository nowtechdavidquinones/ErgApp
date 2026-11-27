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

    /// <summary>How many segments in a row the machine takes in one program; with 1 it is programmed segment by segment.</summary>
    int MaximumSegmentsPerProgram { get; }

    /// <summary>
    /// Programs consecutive segments as one piece: the machine goes from one to the next on its own, and each segment's
    /// measurement comes out of <see cref="WaitForSegmentMeasurementAsync"/> in order.
    /// </summary>
    Task ProgramSegmentsAsync(IReadOnlyList<ErgInterval> segments, CancellationToken cancellationToken);

    IAsyncEnumerable<ErgSample> ReadSamplesAsync(CancellationToken cancellationToken);

    Task<SegmentMeasurement> WaitForSegmentMeasurementAsync(CancellationToken cancellationToken);

    Task<SegmentMeasurement?> TerminateSegmentAsync(CancellationToken cancellationToken);

    /// <summary>Ends whatever is on the monitor and takes it back to its main screen, at the very end of a workout.</summary>
    Task LeaveAsync(CancellationToken cancellationToken);
}

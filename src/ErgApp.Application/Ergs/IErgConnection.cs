using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Ergs;

public interface IErgConnection : IErgConnectionStatus, IAsyncDisposable
{
    string SerialNumber { get; }

    MachineType Machine { get; }

    Task ProgramSegmentAsync(SegmentTarget target, CancellationToken cancellationToken);

    IAsyncEnumerable<ErgSample> ReadSamplesAsync(CancellationToken cancellationToken);

    Task<SegmentMeasurement> WaitForSegmentMeasurementAsync(CancellationToken cancellationToken);

    Task<SegmentMeasurement?> TerminateSegmentAsync(CancellationToken cancellationToken);
}

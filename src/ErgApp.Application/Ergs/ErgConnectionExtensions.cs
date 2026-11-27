using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Ergs;

public static class ErgConnectionExtensions
{
    /// <summary>Programs a single segment on its own.</summary>
    public static Task ProgramSegmentAsync(this IErgConnection connection, SegmentTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        return connection.ProgramSegmentsAsync([new ErgInterval(target)], cancellationToken);
    }
}

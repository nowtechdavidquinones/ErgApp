using System.Threading.Channels;

using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

/// <summary>
/// The athlete's say on the stations no machine measures: «Done» closes the station on screen (snatches, toes-to-bar,
/// the last run), and at the time cap the screen is asked how many repetitions of the station that was cut were done.
/// A station followed by a machine needs nothing: starting on the machine closes it.
/// </summary>
public sealed class ManualSteps
{
    private readonly Channel<DateTimeOffset> _taps = Channel.CreateUnbounded<DateTimeOffset>(new UnboundedChannelOptions { SingleReader = true });

    /// <summary>Asked at the time cap for the repetitions done in the station it cut; null when nobody says.</summary>
    public Func<WorkoutSegment, CancellationToken, Task<int?>>? AskRepetitions { get; set; }

    /// <summary>The athlete finished the station they are on.</summary>
    public void Done(DateTimeOffset at) => _taps.Writer.TryWrite(at);

    /// <summary>The next «Done» from that moment on; a tap left over from an earlier station does not count.</summary>
    internal async Task<DateTimeOffset> WaitDoneAsync(DateTimeOffset notBefore, CancellationToken cancellationToken)
    {
        while (true)
        {
            DateTimeOffset tap = await _taps.Reader.ReadAsync(cancellationToken);
            if (tap >= notBefore)
            {
                return tap;
            }
        }
    }

    internal async Task<int?> RepetitionsAsync(WorkoutSegment segment, CancellationToken cancellationToken)
    {
        if (AskRepetitions is null || segment.Target is not RepsTarget target)
        {
            return null;
        }

        int? said = await AskRepetitions(segment, cancellationToken);
        return said is int repetitions ? Math.Clamp(repetitions, 0, target.Repetitions) : null;
    }
}

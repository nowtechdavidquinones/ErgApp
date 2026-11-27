namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>
/// A running total of the PM5 (time, meters or calories) seen from the current interval of a variable interval workout.
/// The specification does not say whether the PM5 starts these totals again at each interval or keeps adding, so both work:
/// while they keep growing, what earlier intervals did is taken away; once one goes back down, the PM5 restarts them itself.
/// </summary>
internal sealed class Pm5IntervalCounter
{
    private readonly double _tolerance;
    private double _doneBefore;
    private double _previous;
    private bool _restartsEachInterval;

    public Pm5IntervalCounter(double tolerance)
    {
        _tolerance = tolerance;
    }

    public void Restart()
    {
        _doneBefore = 0;
        _previous = 0;
        _restartsEachInterval = false;
    }

    /// <summary>The intervals already closed add up to this much.</summary>
    public void CloseInterval(double doneBefore)
    {
        _doneBefore = doneBefore;
    }

    public double InCurrentInterval(double total)
    {
        if (total < _previous - _tolerance)
        {
            _restartsEachInterval = true;
        }

        _previous = total;
        return _restartsEachInterval ? total : Math.Max(0, total - _doneBefore);
    }
}

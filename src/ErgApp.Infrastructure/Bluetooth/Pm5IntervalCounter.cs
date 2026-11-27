namespace ErgApp.Infrastructure.Bluetooth;

/// <summary>
/// A running total of the PM5 (time, meters or calories) seen from the current interval of a variable interval workout.
/// The specification does not say whether the PM5 starts these totals again at each interval or keeps adding, so both work:
/// while they keep growing, what earlier intervals and rests added is taken away; once one goes back down, the PM5 restarts them itself.
/// </summary>
internal sealed class Pm5IntervalCounter
{
    private readonly double _tolerance;
    private double _closedWork;
    private double _addedDuringRests;
    private double _atRestStart;
    private double _previous;
    private bool _restartsEachInterval;

    public Pm5IntervalCounter(double tolerance)
    {
        _tolerance = tolerance;
    }

    private double DoneBefore => _closedWork + _addedDuringRests;

    public void Restart()
    {
        _closedWork = 0;
        _addedDuringRests = 0;
        _atRestStart = 0;
        _previous = 0;
        _restartsEachInterval = false;
    }

    /// <summary>The intervals already closed add up to this much work.</summary>
    public void CloseInterval(double closedWork)
    {
        _closedWork = closedWork;
    }

    public void StartRest()
    {
        _atRestStart = _previous;
    }

    /// <summary>The work of a new interval starts after a rest the PM5 counted; whatever the total grew meanwhile was the rest.</summary>
    public void ResumeAfterRest(double total)
    {
        if (total < _atRestStart - _tolerance)
        {
            _restartsEachInterval = true;
        }
        else if (!_restartsEachInterval)
        {
            _addedDuringRests += Math.Max(0, total - _atRestStart);
        }

        _previous = total;
    }

    public double InCurrentInterval(double total)
    {
        if (total < _previous - _tolerance)
        {
            _restartsEachInterval = true;
        }

        _previous = total;
        return _restartsEachInterval ? total : Math.Max(0, total - DoneBefore);
    }
}

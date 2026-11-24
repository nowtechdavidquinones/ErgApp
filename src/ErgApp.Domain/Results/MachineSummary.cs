using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;

namespace ErgApp.Domain.Results;

public sealed record MachineSummary
{
    private MachineSummary(MachineType machine, IReadOnlyCollection<SegmentResult> results)
    {
        Machine = machine;
        SegmentCount = results.Count;
        Distance = results.Aggregate(Distance.Zero, (total, result) => total + result.Measurement.Distance);
        ActiveTime = results.Aggregate(TimeSpan.Zero, (total, result) => total + result.Measurement.ElapsedTime);
        Calories = results.Sum(result => result.Measurement.Calories);
        AveragePace = Pace.Calculate(Distance, ActiveTime, machine.PaceReferenceDistance());
        AverageStrokeRate = TimeWeightedAverage(results, result => result.Measurement.AverageStrokeRate);
        AverageWatts = TimeWeightedAverage(results, result => result.Measurement.AverageWatts);
        AverageHeartRate = TimeWeightedHeartRate(results);
    }

    public MachineType Machine { get; }

    public int SegmentCount { get; }

    public Distance Distance { get; }

    public TimeSpan ActiveTime { get; }

    public int Calories { get; }

    public Pace? AveragePace { get; }

    public double AverageStrokeRate { get; }

    public double AverageWatts { get; }

    public double? AverageHeartRate { get; }

    public static MachineSummary From(MachineType machine, IEnumerable<SegmentResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        SegmentResult[] machineResults = [.. results];
        if (machineResults.Length == 0)
        {
            throw new ArgumentException("A machine summary needs at least one result.", nameof(results));
        }

        if (machineResults.Any(result => result.Machine != machine))
        {
            throw new ArgumentException($"Every result must belong to {machine}.", nameof(results));
        }

        return new MachineSummary(machine, machineResults);
    }

    private static double TimeWeightedAverage(IReadOnlyCollection<SegmentResult> results, Func<SegmentResult, int> value)
    {
        double totalSeconds = results.Sum(result => result.Measurement.ElapsedTime.TotalSeconds);
        return results.Sum(result => value(result) * result.Measurement.ElapsedTime.TotalSeconds) / totalSeconds;
    }

    private static double? TimeWeightedHeartRate(IReadOnlyCollection<SegmentResult> results)
    {
        SegmentResult[] withHeartRate = [.. results.Where(result => result.Measurement.AverageHeartRate is not null)];
        if (withHeartRate.Length == 0)
        {
            return null;
        }

        return TimeWeightedAverage(withHeartRate, result => result.Measurement.AverageHeartRate!.Value);
    }
}

using ErgApp.Domain.Machines;

namespace ErgApp.Infrastructure.Simulation;

internal sealed record SimulatedAthlete(double MetersPerSecond, int StrokeRate, int Watts, int HeartRate)
{
    public double CaloriesPerSecond => ((4 * Watts) + 300) / 3600.0;

    public static SimulatedAthlete On(MachineType machine)
    {
        return machine switch
        {
            MachineType.RowErg => new SimulatedAthlete(MetersPerSecond: 4.35, StrokeRate: 28, Watts: 230, HeartRate: 152),
            MachineType.SkiErg => new SimulatedAthlete(MetersPerSecond: 4.1, StrokeRate: 34, Watts: 200, HeartRate: 158),
            MachineType.BikeErg => new SimulatedAthlete(MetersPerSecond: 8.6, StrokeRate: 85, Watts: 210, HeartRate: 148),
            _ => throw new ArgumentOutOfRangeException(nameof(machine), machine, "There is no simulated athlete for this machine."),
        };
    }
}

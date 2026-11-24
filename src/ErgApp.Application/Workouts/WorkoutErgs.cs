using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

public sealed class WorkoutErgs
{
    private readonly Dictionary<MachineType, IErgConnection> _connectionsByMachine;

    public WorkoutErgs(WorkoutPlan plan, IEnumerable<IErgConnection> connections)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(connections);

        IErgConnection[] availableConnections = [.. connections];
        if (availableConnections.Any(connection => connection is null))
        {
            throw new ArgumentException("The connections cannot contain empty entries.", nameof(connections));
        }

        MachineType[] repeatedMachines = [.. availableConnections.GroupBy(connection => connection.Machine).Where(group => group.Count() > 1).Select(group => group.Key)];
        if (repeatedMachines.Length > 0)
        {
            throw new ArgumentException($"Only one connection per machine is allowed. Repeated: {string.Join(", ", repeatedMachines)}.", nameof(connections));
        }

        MachineType[] missingMachines = [.. plan.RequiredMachines.Except(availableConnections.Select(connection => connection.Machine))];
        if (missingMachines.Length > 0)
        {
            throw new ArgumentException($"The plan needs a connection for: {string.Join(", ", missingMachines)}.", nameof(connections));
        }

        MachineType[] unusedMachines = [.. availableConnections.Select(connection => connection.Machine).Except(plan.RequiredMachines)];
        if (unusedMachines.Length > 0)
        {
            throw new ArgumentException($"The plan does not use: {string.Join(", ", unusedMachines)}.", nameof(connections));
        }

        _connectionsByMachine = availableConnections.ToDictionary(connection => connection.Machine);
    }

    public IReadOnlyCollection<IErgConnection> All => _connectionsByMachine.Values;

    public IErgConnection For(MachineType machine)
    {
        return _connectionsByMachine.TryGetValue(machine, out IErgConnection? connection)
            ? connection
            : throw new ArgumentOutOfRangeException(nameof(machine), machine, "This machine is not part of the workout.");
    }
}

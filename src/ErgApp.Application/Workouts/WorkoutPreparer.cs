using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging;

namespace ErgApp.Application.Workouts;

public sealed class WorkoutPreparer(IErgConnector connector, ILogger<WorkoutPreparer> logger)
{
    public async Task<ConnectedErgs> ConnectAsync(
        WorkoutPlan plan,
        IReadOnlyDictionary<MachineType, DiscoveredErg> selectedErgs,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        EnsureSelectionMatchesPlan(plan, selectedErgs);

        IErgConnection[] connections = await Task.WhenAll(
            plan.RequiredMachines.Select(machine => connector.ConnectAsync(selectedErgs[machine], cancellationToken)));

        return new ConnectedErgs(connections, logger);
    }

    private static void EnsureSelectionMatchesPlan(WorkoutPlan plan, IReadOnlyDictionary<MachineType, DiscoveredErg> selectedErgs)
    {
        ArgumentNullException.ThrowIfNull(selectedErgs);

        if (selectedErgs.Values.Any(erg => erg is null))
        {
            throw new ArgumentException("Every selected machine needs an erg.", nameof(selectedErgs));
        }

        MachineType[] missingMachines = [.. plan.RequiredMachines.Except(selectedErgs.Keys)];
        if (missingMachines.Length > 0)
        {
            throw new ArgumentException($"Select an erg for: {string.Join(", ", missingMachines)}.", nameof(selectedErgs));
        }

        MachineType[] unusedMachines = [.. selectedErgs.Keys.Except(plan.RequiredMachines)];
        if (unusedMachines.Length > 0)
        {
            throw new ArgumentException($"The plan does not use: {string.Join(", ", unusedMachines)}.", nameof(selectedErgs));
        }

        if (selectedErgs.Values.DistinctBy(erg => erg.DeviceId).Count() != selectedErgs.Count)
        {
            throw new ArgumentException("The same erg cannot be used for two machines.", nameof(selectedErgs));
        }
    }
}

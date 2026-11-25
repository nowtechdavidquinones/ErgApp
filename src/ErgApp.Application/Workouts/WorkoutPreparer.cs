using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging;

namespace ErgApp.Application.Workouts;

public sealed partial class WorkoutPreparer(
    IErgConnector connector,
    ErgConnectionRetryOptions retryOptions,
    TimeProvider timeProvider,
    ILogger<WorkoutPreparer> logger)
{
    public async Task<ConnectedErgs> ConnectAsync(
        WorkoutPlan plan,
        IReadOnlyDictionary<MachineType, DiscoveredErg> selectedErgs,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        EnsureSelectionMatchesPlan(plan, selectedErgs);

        ConnectionAttempt[] attempts = await Task.WhenAll(
            plan.RequiredMachines.Select(machine => AttemptAsync(machine, selectedErgs[machine], cancellationToken)));

        ConnectedErgs connectedErgs = new(attempts.Select(attempt => attempt.Connection).OfType<IErgConnection>(), logger);
        ErgConnectionFailure[] failures = [.. attempts.Select(attempt => attempt.Failure).OfType<ErgConnectionFailure>()];
        if (failures.Length == 0)
        {
            return connectedErgs;
        }

        await connectedErgs.DisposeAsync();
        cancellationToken.ThrowIfCancellationRequested();
        throw new WorkoutPreparationException(failures);
    }

    private async Task<ConnectionAttempt> AttemptAsync(MachineType machine, DiscoveredErg erg, CancellationToken cancellationToken)
    {
        try
        {
            IErgConnection connection = await ConnectWithRetriesAsync(machine, erg, cancellationToken);
            if (connection.Machine == machine)
            {
                return new ConnectionAttempt(connection, null);
            }

            await using ConnectedErgs mismatchedErg = new([connection], logger);
            ErgMachineMismatchException mismatch = new(machine, connection.Machine, connection.SerialNumber);
            return new ConnectionAttempt(null, new ErgConnectionFailure(machine, erg, mismatch));
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return new ConnectionAttempt(null, new ErgConnectionFailure(machine, erg, exception));
        }
    }

    private async Task<IErgConnection> ConnectWithRetriesAsync(MachineType machine, DiscoveredErg erg, CancellationToken cancellationToken)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await connector.ConnectAsync(erg, machine, cancellationToken);
            }
            catch (Exception exception) when (attempt < retryOptions.MaxAttempts && !cancellationToken.IsCancellationRequested)
            {
                LogConnectionAttemptFailed(logger, machine, erg.SerialNumber, attempt, retryOptions.MaxAttempts, exception);
                await Task.Delay(retryOptions.DelayBetweenAttempts, timeProvider, cancellationToken);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Attempt {Attempt} of {MaxAttempts} to connect {Machine} {SerialNumber} failed; retrying.")]
    private static partial void LogConnectionAttemptFailed(ILogger logger, MachineType machine, string serialNumber, int attempt, int maxAttempts, Exception exception);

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

    private sealed record ConnectionAttempt(IErgConnection? Connection, ErgConnectionFailure? Failure);
}

using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.Ergs;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Results;

namespace ErgApp.Application.FreeWorkouts;

/// <summary>
/// A free workout: connect to a monitor, leave it on its main screen so it starts a Just Row as soon as the athlete moves,
/// stop it when they are done, and keep everything they did.
/// </summary>
public sealed class FreeWorkout(ErgConnectionRetry connections, ICompletedWorkoutRepository repository)
{
    public async Task<IErgConnection> ConnectAsync(DiscoveredErg erg, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(erg);
        IErgConnection connection = await connections.ConnectAsync(erg, expectedMachine: null, cancellationToken);
        try
        {
            await connection.LeaveAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Ends what the monitor is counting and takes its figures for the piece.</summary>
    public static async Task StopAsync(FreeWorkoutTally tally, IErgConnection connection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tally);
        ArgumentNullException.ThrowIfNull(connection);
        SegmentMeasurement? fromMonitor = await connection.TerminateSegmentAsync(cancellationToken);
        tally.Close(connection.Machine, fromMonitor);
    }

    /// <summary>Saves the workout if there was any work in it.</summary>
    public async Task<CompletedWorkout?> SaveAsync(FreeWorkoutTally tally, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tally);
        CompletedWorkout? workout = tally.ToCompletedWorkout(name);
        if (workout is not null)
        {
            await repository.SaveAsync(workout, cancellationToken);
        }

        return workout;
    }
}

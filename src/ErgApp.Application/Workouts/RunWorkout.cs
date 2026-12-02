using System.Runtime.ExceptionServices;

using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

public sealed class RunWorkout(WorkoutPreparer preparer, WorkoutRunner runner, ICompletedWorkoutRepository repository, RunningWorkouts running)
{
    public async Task<CompletedWorkout> ExecuteAsync(
        WorkoutPlan plan,
        IReadOnlyDictionary<MachineType, DiscoveredErg> selectedErgs,
        WorkoutObservers observers,
        CancellationToken cancellationToken,
        WorkoutStart? start = null,
        SharedPlanLink? doneFor = null,
        bool scaled = false)
    {
        ArgumentNullException.ThrowIfNull(observers);
        CompletedWorkout? workout = null;
        WorkoutInterruptedException? interrupted = null;
        using (running.Start())
        {
            await using ConnectedErgs ergs = await preparer.ConnectAsync(plan, selectedErgs, cancellationToken);
            using IDisposable connectionReporting = ErgConnectionReporter.Start(ergs.Connections, observers.ConnectionChanges, observers.Readiness);
            await using IAsyncDisposable sampleReporting = ErgSampleReporter.Start(ergs.Connections, observers.LiveSamples);
            CompletedWorkoutId? kept = null;
            try
            {
                workout = await runner.RunAsync(plan, ergs.Connections, observers.Progress, cancellationToken, start, async soFar =>
                {
                    await repository.SaveAsync(For(soFar, doneFor, scaled), CancellationToken.None);
                    kept = soFar.Id;
                }, observers.Manual);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && kept is CompletedWorkoutId discarded)
            {
                // Cancelling means the athlete does not want this workout: what was kept along the way goes too.
                await repository.DeleteAsync(discarded, CancellationToken.None);
                throw;
            }
            catch (WorkoutInterruptedException interruption) when (interruption.IncompleteWorkout is not null)
            {
                interrupted = interruption;
            }
        }

        // Saved once the workout is over, so the final version is the one that goes to the server.
        if (interrupted is not null)
        {
            await repository.SaveAsync(For(interrupted.IncompleteWorkout!, doneFor, scaled), cancellationToken);
            ExceptionDispatchInfo.Capture(interrupted).Throw();
        }

        CompletedWorkout done = For(workout!, doneFor, scaled);
        await repository.SaveAsync(done, cancellationToken);
        return done;
    }

    /// <summary>The workout as it is kept: for the WOD or contest it was done for, and scaled if the athlete said so.</summary>
    private static CompletedWorkout For(CompletedWorkout workout, SharedPlanLink? link, bool scaled)
    {
        CompletedWorkout kept = link is null ? workout : workout.DoneFor(link);
        return scaled ? kept.Scaled(true) : kept;
    }
}

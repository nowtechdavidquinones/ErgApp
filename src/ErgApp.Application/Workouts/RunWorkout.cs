using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

public sealed class RunWorkout(WorkoutPreparer preparer, WorkoutRunner runner, ICompletedWorkoutRepository repository)
{
    public async Task<CompletedWorkout> ExecuteAsync(
        WorkoutPlan plan,
        IReadOnlyDictionary<MachineType, DiscoveredErg> selectedErgs,
        WorkoutObservers observers,
        CancellationToken cancellationToken,
        WorkoutStart? start = null)
    {
        ArgumentNullException.ThrowIfNull(observers);
        await using ConnectedErgs ergs = await preparer.ConnectAsync(plan, selectedErgs, cancellationToken);
        using IDisposable connectionReporting = ErgConnectionReporter.Start(ergs.Connections, observers.ConnectionChanges, observers.Readiness);
        await using IAsyncDisposable sampleReporting = ErgSampleReporter.Start(ergs.Connections, observers.LiveSamples);
        CompletedWorkout workout;
        CompletedWorkoutId? kept = null;
        try
        {
            workout = await runner.RunAsync(plan, ergs.Connections, observers.Progress, cancellationToken, start, async soFar =>
            {
                await repository.SaveAsync(soFar, CancellationToken.None);
                kept = soFar.Id;
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && kept is CompletedWorkoutId discarded)
        {
            // Cancelling means the athlete does not want this workout: what was kept along the way goes too.
            await repository.DeleteAsync(discarded, CancellationToken.None);
            throw;
        }
        catch (WorkoutInterruptedException interruption) when (interruption.IncompleteWorkout is not null)
        {
            await repository.SaveAsync(interruption.IncompleteWorkout, cancellationToken);
            throw;
        }

        await repository.SaveAsync(workout, cancellationToken);
        return workout;
    }
}

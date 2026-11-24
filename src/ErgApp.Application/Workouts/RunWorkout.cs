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
        IProgress<WorkoutProgress>? progress,
        IProgress<ErgConnectionChange>? connectionChanges,
        CancellationToken cancellationToken)
    {
        await using ConnectedErgs ergs = await preparer.ConnectAsync(plan, selectedErgs, cancellationToken);
        using IDisposable reporting = ErgConnectionReporter.Start(ergs.Connections, connectionChanges);
        CompletedWorkout workout;
        try
        {
            workout = await runner.RunAsync(plan, ergs.Connections, progress, cancellationToken);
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

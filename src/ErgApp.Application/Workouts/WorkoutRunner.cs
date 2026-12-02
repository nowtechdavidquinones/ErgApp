using ErgApp.Application.Ergs;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ErgApp.Application.Workouts;

public sealed class WorkoutRunner(TimeProvider timeProvider, ILogger<WorkoutRunner>? logger = null)
{
    private readonly ILogger _logger = logger ?? NullLogger<WorkoutRunner>.Instance;

    public async Task<CompletedWorkout> RunAsync(
        WorkoutPlan plan,
        IEnumerable<IErgConnection> connections,
        IProgress<WorkoutProgress>? progress,
        CancellationToken cancellationToken,
        WorkoutStart? start = null,
        Func<CompletedWorkout, Task>? keepSoFar = null,
        ManualSteps? manual = null)
    {
        WorkoutRun run = new(plan, new WorkoutErgs(plan, connections), timeProvider, progress, _logger, start, keepSoFar, manual);
        try
        {
            await run.ExecuteAsync(cancellationToken);
        }
        catch (ErgConnectionLostException connectionLost)
        {
            CompletedWorkout? incomplete = run.Results.Count == 0
                ? null
                : new CompletedWorkout(run.Id, plan, run.Results, run.ClockStartedAt, isInterrupted: true);
            throw new WorkoutInterruptedException(plan, incomplete, connectionLost);
        }
        finally
        {
            await run.ReleaseProgrammedErgsAsync();
        }

        if (run.Results.Count == 0)
        {
            throw new InvalidOperationException("The time cap ended the workout before any segment started.");
        }

        return new CompletedWorkout(run.Id, plan, run.Results, run.ClockStartedAt);
    }
}

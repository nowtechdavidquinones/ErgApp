using System.Runtime.ExceptionServices;

using ErgApp.Application.CompletedWorkouts;
using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

namespace ErgApp.Application.Workouts;

public sealed class RunWorkout(WorkoutPreparer preparer, WorkoutRunner runner, ICompletedWorkoutRepository repository, RunningWorkouts running, TimeProvider timeProvider, HeartRate.HeartRateSource? heartRate = null)
{
    public async Task<CompletedWorkout> ExecuteAsync(
        WorkoutPlan plan,
        IReadOnlyDictionary<MachineType, DiscoveredErg> selectedErgs,
        WorkoutObservers observers,
        CancellationToken cancellationToken,
        WorkoutStart? start = null,
        SharedPlanLink? doneFor = null,
        bool scaled = false,
        PaceGuide? pace = null)
    {
        ArgumentNullException.ThrowIfNull(observers);
        CompletedWorkout? workout = null;
        WorkoutInterruptedException? interrupted = null;
        StrokeTraceRecorder trace = new(timeProvider);
        using (running.Start())
        {
            await using ConnectedErgs ergs = await preparer.ConnectAsync(plan, selectedErgs, cancellationToken);
            using IDisposable connectionReporting = ErgConnectionReporter.Start(ergs.Connections, observers.ConnectionChanges, observers.Readiness);
            IProgress<ErgLiveSample> samples = observers.LiveSamples is { } live ? new BothProgress<ErgLiveSample>(live, trace) : trace;
            await using IAsyncDisposable sampleReporting = ErgSampleReporter.Start(ergs.Connections, heartRate is null ? samples : new HeartRateFill(samples, heartRate));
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
            await repository.SaveAsync(For(Paced(trace.Attach(interrupted.IncompleteWorkout!), pace), doneFor, scaled), cancellationToken);
            ExceptionDispatchInfo.Capture(interrupted).Throw();
        }

        CompletedWorkout done = For(Paced(trace.Attach(workout!), pace), doneFor, scaled);
        await repository.SaveAsync(done, cancellationToken);
        return done;
    }

    /// <summary>A sample without the monitor's heart rate takes the strap's, so the live screen and the trace both have it.</summary>
    private sealed class HeartRateFill(IProgress<ErgLiveSample> inner, HeartRate.HeartRateSource source) : IProgress<ErgLiveSample>
    {
        public void Report(ErgLiveSample value)
            => inner.Report(value.Sample.HeartRate is null && source.Current is int beats ? value with { Sample = value.Sample.WithHeartRate(beats) } : value);
    }

    /// <summary>A sample goes to the live screen and to the trace alike.</summary>
    private sealed class BothProgress<T>(IProgress<T> first, IProgress<T> second) : IProgress<T>
    {
        public void Report(T value)
        {
            second.Report(value);
            first.Report(value);
        }
    }

    /// <summary>Each machine segment keeps the pace or power the athlete aimed at, as worked out when they started.</summary>
    private static CompletedWorkout Paced(CompletedWorkout workout, PaceGuide? pace)
        => pace is null ? workout : workout.Paced(result => pace.BandFor(result.Segment)).Powered(result => pace.PowerBandFor(result.Segment));

    /// <summary>The workout as it is kept: for the WOD or contest it was done for, and scaled if the athlete said so.</summary>
    private static CompletedWorkout For(CompletedWorkout workout, SharedPlanLink? link, bool scaled)
    {
        CompletedWorkout kept = link is null ? workout : workout.DoneFor(link);
        return scaled ? kept.Scaled(true) : kept;
    }
}

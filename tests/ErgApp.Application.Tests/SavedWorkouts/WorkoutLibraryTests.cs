using ErgApp.Application.SavedWorkouts;
using ErgApp.Application.Tests.Fakes;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.SavedWorkouts;

public sealed class WorkoutLibraryTests
{
    private static readonly DateTimeOffset s_monday = new(2026, 11, 30, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeSavedWorkoutRepository _saved = new();
    private readonly FakeCompletedWorkoutRepository _done = new();
    private readonly FakeTimeProvider _clock = new(s_monday);
    private readonly WorkoutLibrary _library;

    public WorkoutLibraryTests()
    {
        _library = new WorkoutLibrary(_saved, _done, _clock);
    }

    [Fact]
    public async Task SaveAsync_ANewWorkout_KeepsItWithTheTimeItWasSaved()
    {
        WorkoutPlan plan = Plan("Escalera");

        SavedWorkout saved = await _library.SaveAsync(plan, CancellationToken.None);

        Assert.Equal(plan.Id, saved.Id);
        Assert.Equal(s_monday, saved.SavedAt);
        Assert.False(saved.IsFavorite);
        Assert.Single(_saved.Saved);
    }

    [Fact]
    public async Task SaveAsync_AFavouriteAgain_ReplacesItAndStaysAFavourite()
    {
        WorkoutPlan plan = Plan("Escalera");
        await _library.SaveAsync(plan, CancellationToken.None);
        await _library.SetFavoriteAsync(plan.Id, isFavorite: true, CancellationToken.None);
        WorkoutPlan renamed = new(plan.Id, "Escalera larga", plan.Blocks, plan.Scoring);

        await _library.SaveAsync(renamed, CancellationToken.None);

        SavedWorkout only = Assert.Single(_saved.Saved);
        Assert.Equal("Escalera larga", only.Plan.Name);
        Assert.True(only.IsFavorite);
    }

    [Fact]
    public async Task ListAsync_ShowsTheLastTimeEachOneWasDoneOnTheMachines()
    {
        WorkoutPlan plan = Plan("5 x 500");
        await _library.SaveAsync(plan, CancellationToken.None);
        await _done.SaveAsync(Done(plan, s_monday.AddDays(-3)), CancellationToken.None);
        CompletedWorkout latest = Done(plan, s_monday.AddDays(-1));
        await _done.SaveAsync(latest, CancellationToken.None);
        await _done.SaveAsync(Done(Plan("Otro"), s_monday.AddHours(-1)), CancellationToken.None);

        SavedWorkoutEntry entry = Assert.Single(await _library.ListAsync(CancellationToken.None));

        Assert.Equal(latest.Id, entry.LastDone?.Id);
    }

    [Fact]
    public async Task ListAsync_ResultsTypedInByHand_AreNotTheLastTimeItWasDone()
    {
        WorkoutPlan plan = Plan("5 x 500");
        await _library.SaveAsync(plan, CancellationToken.None);
        await _done.SaveAsync(Done(plan, s_monday.AddDays(1), manual: true), CancellationToken.None);

        SavedWorkoutEntry entry = Assert.Single(await _library.ListAsync(CancellationToken.None));

        Assert.Null(entry.LastDone);
    }

    [Fact]
    public async Task ListAsync_PutsTheLastSavedOrDoneFirst()
    {
        WorkoutPlan old = Plan("Viejo");
        WorkoutPlan recent = Plan("Reciente");
        WorkoutPlan doneToday = Plan("Hecho hoy");
        await _library.SaveAsync(doneToday, CancellationToken.None);
        _clock.Advance(TimeSpan.FromDays(1));
        await _library.SaveAsync(old, CancellationToken.None);
        _clock.Advance(TimeSpan.FromDays(1));
        await _library.SaveAsync(recent, CancellationToken.None);
        await _done.SaveAsync(Done(doneToday, _clock.GetUtcNow().AddHours(1)), CancellationToken.None);

        IReadOnlyList<SavedWorkoutEntry> entries = await _library.ListAsync(CancellationToken.None);

        Assert.Equal(["Hecho hoy", "Reciente", "Viejo"], entries.Select(entry => entry.Workout.Plan.Name));
    }

    [Fact]
    public async Task SetFavoriteAsync_AnUnknownWorkout_DoesNothing()
    {
        await _library.SetFavoriteAsync(WorkoutPlanId.New(), isFavorite: true, CancellationToken.None);

        Assert.Empty(_saved.Saved);
    }

    [Fact]
    public async Task DeleteAsync_RemovesItButNotWhatWasDone()
    {
        WorkoutPlan plan = Plan("5 x 500");
        await _library.SaveAsync(plan, CancellationToken.None);
        await _done.SaveAsync(Done(plan, s_monday), CancellationToken.None);

        await _library.DeleteAsync(plan.Id, CancellationToken.None);

        Assert.Empty(await _library.ListAsync(CancellationToken.None));
        Assert.Single(_done.Saved);
    }

    private static WorkoutPlan Plan(string name)
    {
        WorkoutSegment row = new(MachineType.RowErg, new DistanceTarget(Distance.FromMeters(500)));
        return new WorkoutPlan(WorkoutPlanId.New(), name, [new WorkoutBlock([row], rounds: 1)], new ForTimeScoring(TransitionTiming.Included));
    }

    private static CompletedWorkout Done(WorkoutPlan plan, DateTimeOffset startedAt, bool manual = false)
    {
        SegmentMeasurement measurement = new(Distance.FromMeters(500), TimeSpan.FromMinutes(2), 30, 28, 200, null);
        return new CompletedWorkout(CompletedWorkoutId.New(), plan, [new SegmentResult(plan.Segments[0], startedAt, measurement)], startedAt) { IsManualEntry = manual };
    }
}

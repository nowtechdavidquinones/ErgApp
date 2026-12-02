using ErgApp.App.Tests.Fakes;
using ErgApp.App.Workout;
using ErgApp.Application.HeartRate;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.App.Tests.Workout;

public sealed class RunExtrasViewModelTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeHeartRateSettings _settings = new();

    public RunExtrasViewModelTests() => TestCulture.Use();

    private RunExtrasViewModel Extras(params CompletedWorkout[] history)
        => new(new FakeHistory(history), new HeartRateSource(new NoMonitors(), _clock, NullLogger<HeartRateSource>.Instance), _settings, _clock);

    [Fact]
    public async Task TheBestEarlierRun_IsOffered_ButNotTakenUnlessTheAthleteSaysSo()
    {
        WorkoutPlan plan = Workouts.Row2K();
        RunExtrasViewModel extras = Extras(Workouts.Done(plan, 430, Workouts.Trace), Workouts.Done(plan, 415, Workouts.Trace, daysAgo: 2));

        await extras.PrepareAsync(plan, isShared: false, CancellationToken.None);

        Assert.True(extras.HasGhostOffer);
        Assert.False(extras.UsesGhost);
        Assert.Null(extras.Ghost);
        Assert.Contains("6:55", extras.GhostOfferText, StringComparison.Ordinal);

        extras.UsesGhost = true;
        Assert.Equal(TimeSpan.FromSeconds(415), extras.Ghost!.Workout.Score.Time);
    }

    [Fact]
    public async Task TheRunTheAthleteChose_IsTakenStraightAway_EvenForABoxWod()
    {
        WorkoutPlan plan = Workouts.Row2K();
        CompletedWorkout chosen = Workouts.Done(plan, 430, Workouts.Trace);
        RunExtrasViewModel extras = Extras(chosen, Workouts.Done(plan, 400, Workouts.Trace));

        extras.RaceAgainst(chosen);
        await extras.PrepareAsync(plan, isShared: true, CancellationToken.None);

        Assert.True(extras.UsesGhost);
        Assert.Same(chosen, extras.Ghost!.Workout);
    }

    [Fact]
    public async Task ABoxWodOrAContest_IsNotRacedAgainstAnEarlierRunByItself()
    {
        WorkoutPlan plan = Workouts.Row2K();
        RunExtrasViewModel extras = Extras(Workouts.Done(plan, 415, Workouts.Trace));

        await extras.PrepareAsync(plan, isShared: true, CancellationToken.None);

        Assert.False(extras.HasGhostOffer);
    }

    [Fact]
    public async Task AnotherWorkout_ForgetsTheChoice()
    {
        WorkoutPlan plan = Workouts.Row2K();
        CompletedWorkout chosen = Workouts.Done(plan, 430, Workouts.Trace);
        RunExtrasViewModel extras = Extras(chosen);
        extras.RaceAgainst(chosen);
        await extras.PrepareAsync(plan, isShared: false, CancellationToken.None);

        extras.Forget();

        Assert.False(extras.HasGhostOffer);
        Assert.Null(extras.Ghost);
    }

    [Fact]
    public async Task TheStrap_IsNamedBeforeTheStart_AndWithoutOneThereIsNothingToConnect()
    {
        RunExtrasViewModel extras = Extras();

        await extras.PrepareAsync(null, isShared: false, CancellationToken.None);
        Assert.Empty(extras.HeartRateStatus);
        Assert.True(await extras.ConnectStrapAsync(CancellationToken.None));

        _settings.MonitorId = "strap";
        _settings.MonitorName = "HRM-Pro";
        await extras.PrepareAsync(null, isShared: false, CancellationToken.None);
        Assert.Contains("HRM-Pro", extras.HeartRateStatus, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMaximum_ComesFromTheSettings_OrTheAge()
    {
        RunExtrasViewModel extras = Extras();
        Assert.Null(extras.HeartRateMaximum());

        _settings.BirthYear = 1986;
        Assert.Equal(180, extras.HeartRateMaximum());

        _settings.MaximumHeartRate = 192;
        Assert.Equal(192, extras.HeartRateMaximum());
    }
}

using ErgApp.Application.Ergs;
using ErgApp.Application.FreeWorkouts;
using ErgApp.Application.Tests.Fakes;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.FreeWorkouts;

public sealed class FreeWorkoutTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 30, 18, 0, 0, TimeSpan.Zero));
    private readonly FakeErgConnector _connector = new();
    private readonly FakeCompletedWorkoutRepository _repository = new();
    private readonly DiscoveredErg _erg = new("device-1", "430000001");

    [Fact]
    public async Task ConnectAsync_LeavesTheMonitorOnItsMainScreenForAJustRow()
    {
        await using FakeErgConnection row = new(MachineType.RowErg, _clock);
        _connector.WillConnect(_erg, row);

        IErgConnection connection = await Free().ConnectAsync(_erg, CancellationToken.None);

        Assert.Same(row, connection);
        Assert.True(row.HasLeft);
    }

    [Fact]
    public async Task StopAndSave_KeepTheMonitorFiguresAndSaveTheWorkout()
    {
        await using FakeErgConnection row = new(MachineType.RowErg, _clock);
        row.WhenTerminatedWillReport(new SegmentMeasurement(Distance.FromMeters(1000), TimeSpan.FromMinutes(4), 60, 24, 180, null));
        FreeWorkoutTally tally = new(_clock);
        tally.Observe(MachineType.RowErg, new ErgSample(TimeSpan.FromSeconds(235), Distance.FromMeters(980), 24, 180, null));

        await FreeWorkout.StopAsync(tally, row, CancellationToken.None);
        CompletedWorkout? workout = await Free().SaveAsync(tally, "Entreno libre", CancellationToken.None);

        Assert.Equal(Distance.FromMeters(1000), workout?.TotalDistance);
        Assert.Same(workout, Assert.Single(_repository.Saved));
    }

    [Fact]
    public async Task SaveAsync_WithoutWork_SavesNothing()
    {
        CompletedWorkout? workout = await Free().SaveAsync(new FreeWorkoutTally(_clock), "Entreno libre", CancellationToken.None);

        Assert.Null(workout);
        Assert.Empty(_repository.Saved);
    }

    [Fact]
    public async Task ConnectAsync_KeepsTryingUntilASleepingMonitorWakesUp()
    {
        await using FakeErgConnection row = new(MachineType.RowErg, _clock);
        _connector.WillFail(_erg, new TimeoutException("PM5 dormido"));
        _connector.WillFail(_erg, new TimeoutException("PM5 dormido"));
        _connector.WillConnect(_erg, row);

        IErgConnection connection = await Free().ConnectAsync(_erg, CancellationToken.None);

        Assert.Same(row, connection);
        Assert.Equal(3, _connector.AttemptsFor(_erg));
    }

    private FreeWorkout Free() => new(
        new ErgConnectionRetry(_connector, new ErgConnectionRetryOptions(maxAttempts: 3, delayBetweenAttempts: TimeSpan.Zero), _clock, NullLogger<ErgConnectionRetry>.Instance),
        _repository);
}

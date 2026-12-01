using ErgApp.Application.Ergs;
using ErgApp.Application.Tests.Fakes;
using ErgApp.Application.Workouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Workouts;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Application.Tests.Workouts;

public sealed class WorkoutPreparerTests
{
    private static readonly WorkoutPlan s_skiAndRow = new(
        "Ski y remo",
        [Segment(MachineType.SkiErg), Segment(MachineType.RowErg)],
        TransitionTiming.Included);

    private static readonly DiscoveredErg s_skiDevice = new("device-ski", "430000001");
    private static readonly DiscoveredErg s_rowDevice = new("device-row", "430000002");

    private static readonly ErgConnectionRetryOptions s_threeQuickAttempts = new(maxAttempts: 3, delayBetweenAttempts: TimeSpan.Zero);

    private readonly FakeErgConnector _connector = new();
    private readonly FakeTimeProvider _clock = new();

    [Fact]
    public async Task ConnectAsync_ConnectsEverySelectedErg()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, serialNumber: s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, serialNumber: s_rowDevice.SerialNumber);
        _connector.WillConnect(s_skiDevice, ski);
        _connector.WillConnect(s_rowDevice, row);

        await using ConnectedErgs ergs = await Preparer().ConnectAsync(s_skiAndRow, Selection(s_skiDevice, s_rowDevice), CancellationToken.None);

        Assert.Equal([ski, row], ergs.Connections);
    }

    [Fact]
    public async Task ConnectAsync_WithMissingMachine_ThrowsBeforeConnecting()
    {
        Dictionary<MachineType, DiscoveredErg> selection = new() { [MachineType.SkiErg] = s_skiDevice };

        await Assert.ThrowsAsync<ArgumentException>(() => Preparer().ConnectAsync(s_skiAndRow, selection, CancellationToken.None));

        Assert.Equal(0, _connector.AttemptsFor(s_skiDevice));
    }

    [Fact]
    public async Task ConnectAsync_WithMachineTheWorkoutDoesNotUse_Throws()
    {
        Dictionary<MachineType, DiscoveredErg> selection = Selection(s_skiDevice, s_rowDevice);
        selection[MachineType.BikeErg] = new DiscoveredErg("device-bike", "430000003");

        await Assert.ThrowsAsync<ArgumentException>(() => Preparer().ConnectAsync(s_skiAndRow, selection, CancellationToken.None));
    }

    [Fact]
    public async Task ConnectAsync_WithTheSameErgForTwoMachines_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(
            () => Preparer().ConnectAsync(s_skiAndRow, Selection(s_rowDevice, s_rowDevice), CancellationToken.None));
    }

    [Fact]
    public async Task ConnectAsync_WhenAnErgFails_ClosesTheOpenedOnesAndReportsTheFailure()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, serialNumber: s_skiDevice.SerialNumber);
        TimeoutException cause = new();
        _connector.WillConnect(s_skiDevice, ski);
        _connector.WillFail(s_rowDevice, cause);

        WorkoutPreparationException exception = await Assert.ThrowsAsync<WorkoutPreparationException>(
            () => Preparer().ConnectAsync(s_skiAndRow, Selection(s_skiDevice, s_rowDevice), CancellationToken.None));

        Assert.True(ski.IsDisposed);
        ErgConnectionFailure failure = Assert.Single(exception.Failures);
        Assert.Equal(new ErgConnectionFailure(MachineType.RowErg, s_rowDevice, cause), failure);
        Assert.Contains(s_rowDevice.SerialNumber, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConnectAsync_WhenEveryErgFails_ReportsThemAll()
    {
        _connector.WillFail(s_skiDevice, new TimeoutException());
        _connector.WillFail(s_rowDevice, new TimeoutException());

        WorkoutPreparationException exception = await Assert.ThrowsAsync<WorkoutPreparationException>(
            () => Preparer().ConnectAsync(s_skiAndRow, Selection(s_skiDevice, s_rowDevice), CancellationToken.None));

        Assert.Equal([MachineType.SkiErg, MachineType.RowErg], exception.Failures.Select(failure => failure.Machine));
    }

    [Fact]
    public async Task ConnectAsync_WhenCancelled_ClosesTheOpenedOnesAndStops()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, serialNumber: s_skiDevice.SerialNumber);
        using CancellationTokenSource cancellation = new();
        _connector.WillConnect(s_skiDevice, ski);
        _connector.WillBeCancelledWhileConnecting(s_rowDevice, cancellation);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Preparer().ConnectAsync(s_skiAndRow, Selection(s_skiDevice, s_rowDevice), cancellation.Token));

        Assert.True(ski.IsDisposed);
    }

    [Fact]
    public async Task ConnectAsync_WhenTheErgIsAnotherMachine_ClosesItAndReportsTheMismatch()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, serialNumber: s_skiDevice.SerialNumber);
        await using FakeErgConnection skiPickedAsRow = new(MachineType.SkiErg, serialNumber: s_rowDevice.SerialNumber);
        _connector.WillConnect(s_skiDevice, ski);
        _connector.WillConnect(s_rowDevice, skiPickedAsRow);

        WorkoutPreparationException exception = await Assert.ThrowsAsync<WorkoutPreparationException>(
            () => Preparer().ConnectAsync(s_skiAndRow, Selection(s_skiDevice, s_rowDevice), CancellationToken.None));

        Assert.True(skiPickedAsRow.IsDisposed);
        Assert.True(ski.IsDisposed);
        ErgMachineMismatchException mismatch = Assert.IsType<ErgMachineMismatchException>(Assert.Single(exception.Failures).Cause);
        Assert.Equal(MachineType.RowErg, mismatch.Expected);
        Assert.Equal(MachineType.SkiErg, mismatch.Actual);
    }

    [Fact]
    public async Task ConnectAsync_WhenAnErgFailsOnce_RetriesAndConnects()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, serialNumber: s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, serialNumber: s_rowDevice.SerialNumber);
        _connector.WillConnect(s_skiDevice, ski);
        _connector.WillFail(s_rowDevice, new TimeoutException());
        _connector.WillConnect(s_rowDevice, row);

        await using ConnectedErgs ergs = await Preparer(s_threeQuickAttempts).ConnectAsync(s_skiAndRow, Selection(s_skiDevice, s_rowDevice), CancellationToken.None);

        Assert.Equal([ski, row], ergs.Connections);
        Assert.Equal(2, _connector.AttemptsFor(s_rowDevice));
    }

    [Fact]
    public async Task ConnectAsync_WhenAnErgKeepsFailing_GivesUpAfterTheLastAttempt()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, serialNumber: s_skiDevice.SerialNumber);
        TimeoutException lastCause = new();
        _connector.WillConnect(s_skiDevice, ski);
        _connector.WillFail(s_rowDevice, new TimeoutException());
        _connector.WillFail(s_rowDevice, new TimeoutException());
        _connector.WillFail(s_rowDevice, lastCause);

        WorkoutPreparationException exception = await Assert.ThrowsAsync<WorkoutPreparationException>(
            () => Preparer(s_threeQuickAttempts).ConnectAsync(s_skiAndRow, Selection(s_skiDevice, s_rowDevice), CancellationToken.None));

        Assert.Same(lastCause, Assert.Single(exception.Failures).Cause);
        Assert.Equal(3, _connector.AttemptsFor(s_rowDevice));
        Assert.True(ski.IsDisposed);
    }

    [Fact]
    public async Task ConnectAsync_WaitsBetweenAttempts()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, serialNumber: s_skiDevice.SerialNumber);
        await using FakeErgConnection row = new(MachineType.RowErg, serialNumber: s_rowDevice.SerialNumber);
        _connector.WillConnect(s_skiDevice, ski);
        _connector.WillFail(s_rowDevice, new TimeoutException());
        _connector.WillConnect(s_rowDevice, row);
        ErgConnectionRetryOptions slowRetries = new(maxAttempts: 2, delayBetweenAttempts: TimeSpan.FromSeconds(5));

        Task<ConnectedErgs> preparation = Preparer(slowRetries).ConnectAsync(s_skiAndRow, Selection(s_skiDevice, s_rowDevice), CancellationToken.None);

        Assert.False(preparation.IsCompleted);
        Assert.Equal(1, _connector.AttemptsFor(s_rowDevice));
        _clock.Advance(TimeSpan.FromSeconds(5));
        await using ConnectedErgs ergs = await preparation;
        Assert.Equal(2, _connector.AttemptsFor(s_rowDevice));
    }

    [Fact]
    public async Task ConnectAsync_WhenTheErgIsAnotherMachine_DoesNotRetry()
    {
        await using FakeErgConnection ski = new(MachineType.SkiErg, serialNumber: s_skiDevice.SerialNumber);
        await using FakeErgConnection skiPickedAsRow = new(MachineType.SkiErg, serialNumber: s_rowDevice.SerialNumber);
        _connector.WillConnect(s_skiDevice, ski);
        _connector.WillConnect(s_rowDevice, skiPickedAsRow);

        await Assert.ThrowsAsync<WorkoutPreparationException>(
            () => Preparer(s_threeQuickAttempts).ConnectAsync(s_skiAndRow, Selection(s_skiDevice, s_rowDevice), CancellationToken.None));

        Assert.Equal(1, _connector.AttemptsFor(s_rowDevice));
    }

    private WorkoutPreparer Preparer()
    {
        return Preparer(new ErgConnectionRetryOptions(maxAttempts: 1, delayBetweenAttempts: TimeSpan.Zero));
    }

    private WorkoutPreparer Preparer(ErgConnectionRetryOptions retryOptions)
    {
        return new WorkoutPreparer(new ErgConnectionRetry(_connector, retryOptions, _clock, NullLogger<ErgConnectionRetry>.Instance), NullLogger<WorkoutPreparer>.Instance);
    }

    private static Dictionary<MachineType, DiscoveredErg> Selection(DiscoveredErg ski, DiscoveredErg row)
    {
        return new Dictionary<MachineType, DiscoveredErg>
        {
            [MachineType.SkiErg] = ski,
            [MachineType.RowErg] = row,
        };
    }

    private static WorkoutSegment Segment(MachineType machine)
    {
        return new WorkoutSegment(machine, new DistanceTarget(Distance.FromMeters(500)));
    }
}

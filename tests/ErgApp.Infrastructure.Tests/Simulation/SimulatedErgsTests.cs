using ErgApp.Application.Ergs;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Domain.Workouts;
using ErgApp.Infrastructure.Simulation;

using Microsoft.Extensions.Time.Testing;

namespace ErgApp.Infrastructure.Tests.Simulation;

public sealed class SimulatedErgsTests
{
    private static readonly TimeSpan s_wait = TimeSpan.FromSeconds(30);
    private readonly FakeTimeProvider _time = new();

    [Fact]
    public async Task ScanAsync_FindsARowerASkiAndABike()
    {
        List<string> found = [];
        Task scanning = Task.Run(async () =>
        {
            await foreach (DiscoveredErg erg in new SimulatedErgScanner(_time).ScanAsync(CancellationToken.None))
            {
                found.Add(erg.SerialNumber);
            }
        });

        await AdvanceTimeUntilAsync(scanning);

        Assert.Equal(["SIM-ROW", "SIM-SKI", "SIM-BIKE"], found);
    }

    [Fact]
    public async Task ConnectAsync_ARealPm5_Throws()
    {
        SimulatedErgConnector connector = new(_time);

        await Assert.ThrowsAsync<InvalidOperationException>(() => connector.ConnectAsync(new DiscoveredErg("device", "430000001"), null, CancellationToken.None));
    }

    [Fact]
    public async Task AProgrammedDistance_EndsWithAMeasurementOfExactlyThatDistance()
    {
        await using IErgConnection rower = await ConnectAsync("SIM-ROW");
        Assert.Equal(MachineType.RowErg, rower.Machine);

        await rower.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None);
        SegmentMeasurement measurement = await AdvanceTimeUntilAsync(rower.WaitForSegmentMeasurementAsync(CancellationToken.None));

        Assert.Equal(Distance.FromMeters(500), measurement.Distance);
        Assert.InRange(measurement.ElapsedTime, TimeSpan.FromSeconds(110), TimeSpan.FromSeconds(120));
        Assert.True(measurement.Calories > 0);
    }

    [Fact]
    public async Task SeveralSegmentsInOneProgram_EndOneAfterAnotherEachFromZero()
    {
        await using IErgConnection bike = await ConnectAsync("SIM-BIKE");

        await bike.ProgramSegmentsAsync(
            [new ErgInterval(new DistanceTarget(Distance.FromMeters(300))), new ErgInterval(new DistanceTarget(Distance.FromMeters(200)))],
            CancellationToken.None);
        SegmentMeasurement first = await AdvanceTimeUntilAsync(bike.WaitForSegmentMeasurementAsync(CancellationToken.None));
        SegmentMeasurement second = await AdvanceTimeUntilAsync(bike.WaitForSegmentMeasurementAsync(CancellationToken.None));

        Assert.Equal(Distance.FromMeters(300), first.Distance);
        Assert.Equal(Distance.FromMeters(200), second.Distance);
        Assert.True(second.ElapsedTime < first.ElapsedTime);
    }

    [Fact]
    public async Task AProgrammedCaloriesTarget_EndsAtThoseCalories()
    {
        await using IErgConnection bike = await ConnectAsync("SIM-BIKE");

        await bike.ProgramSegmentAsync(new CaloriesTarget(5), CancellationToken.None);
        SegmentMeasurement measurement = await AdvanceTimeUntilAsync(bike.WaitForSegmentMeasurementAsync(CancellationToken.None));

        Assert.Equal(5, measurement.Calories);
    }

    [Fact]
    public async Task WhileRowing_SendsLiveSamples()
    {
        await using IErgConnection ski = await ConnectAsync("SIM-SKI");
        await ski.ProgramSegmentAsync(new TimeTarget(TimeSpan.FromMinutes(1)), CancellationToken.None);
        await using IAsyncEnumerator<ErgSample> samples = ski.ReadSamplesAsync(CancellationToken.None).GetAsyncEnumerator();

        Assert.True(await AdvanceTimeUntilAsync(samples.MoveNextAsync().AsTask()));
        Assert.Equal(34, samples.Current.StrokeRate);
    }

    [Fact]
    public async Task TerminateSegmentAsync_BeforeTheFirstStroke_GivesNothing()
    {
        await using IErgConnection rower = await ConnectAsync("SIM-ROW");
        await rower.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(500)), CancellationToken.None);

        Assert.Null(await rower.TerminateSegmentAsync(CancellationToken.None));
    }

    [Fact]
    public async Task TerminateSegmentAsync_MidSegment_GivesWhatWasDone()
    {
        await using IErgConnection rower = await ConnectAsync("SIM-ROW");
        await rower.ProgramSegmentAsync(new DistanceTarget(Distance.FromMeters(2000)), CancellationToken.None);
        await using IAsyncEnumerator<ErgSample> samples = rower.ReadSamplesAsync(CancellationToken.None).GetAsyncEnumerator();
        await AdvanceTimeUntilAsync(samples.MoveNextAsync().AsTask());

        SegmentMeasurement? partial = await rower.TerminateSegmentAsync(CancellationToken.None);

        Assert.NotNull(partial);
        Assert.True(partial.Distance < Distance.FromMeters(2000));
    }

    [Fact]
    public async Task DisposeAsync_EndsTheSamples()
    {
        IErgConnection rower = await ConnectAsync("SIM-ROW");

        await rower.DisposeAsync();

        Assert.Equal(ErgConnectionState.Disconnected, rower.State);
        await foreach (ErgSample unused in rower.ReadSamplesAsync(CancellationToken.None))
        {
            Assert.Fail("No samples after closing.");
        }
    }

    private Task<IErgConnection> ConnectAsync(string serialNumber)
    {
        return new SimulatedErgConnector(_time).ConnectAsync(SimulatedErgs.All.Single(erg => erg.SerialNumber == serialNumber), null, CancellationToken.None);
    }

    private async Task AdvanceTimeUntilAsync(Task done)
    {
        using CancellationTokenSource timeout = new(s_wait);
        while (!done.IsCompleted)
        {
            _time.Advance(TimeSpan.FromMilliseconds(250));
            await Task.Delay(1, timeout.Token);
        }

        await done;
    }

    private async Task<T> AdvanceTimeUntilAsync<T>(Task<T> done)
    {
        await AdvanceTimeUntilAsync((Task)done);
        return await done;
    }
}

using ErgApp.Application.Ergs;
using ErgApp.Domain.Measures;
using ErgApp.Domain.Results;
using ErgApp.Infrastructure.Bluetooth;

namespace ErgApp.Infrastructure.Tests.Bluetooth;

/// <summary>A free workout: nothing programmed, the athlete just rows from the main screen.</summary>
public sealed partial class Pm5ErgConnectionTests
{
    [Fact]
    public async Task JustRow_WithNothingProgrammed_SendsTheLiveFiguresAndTheTerminateKeepsThem()
    {
        await using Pm5ErgConnection connection = await StartConnectionAsync();
        await connection.LeaveAsync(CancellationToken.None);

        Notify(_generalStatus, Pm5Payloads.GeneralStatus(elapsedHundredths: 6000, distanceTenths: 2500, workoutState: 0x01, workoutType: 0x01));
        List<ErgSample> samples = await SamplesSoFarAsync(connection);
        SegmentMeasurement? measurement = await connection.TerminateSegmentAsync(CancellationToken.None);

        Assert.Equal(Distance.FromMeters(250), samples[^1].Distance);
        Assert.NotNull(measurement);
        Assert.Equal(TimeSpan.FromSeconds(60), measurement.ElapsedTime);
        Assert.Equal(Distance.FromMeters(250), measurement.Distance);
    }
}

using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Domain.Tests;

public sealed class ResultIntegrityTests
{
    private static readonly DateTimeOffset s_start = new(2026, 12, 1, 17, 0, 0, TimeSpan.FromHours(1));

    private static ResultInput Row(int meters, double seconds, int watts, int rate = 26, int? strokes = null, int? maximumWatts = null, int? heartRate = null, int? maximumHeartRate = null, ResultOrigin origin = ResultOrigin.Monitor)
        => new("Remo", origin, ResultScoring.ForTime, true, 1, false, s_start,
        [
            new SegmentInput(ErgMachine.Row, null, SegmentTargetKind.Meters, meters, s_start, TimeSpan.FromSeconds(seconds), meters, meters / 20, rate, watts, heartRate, strokes, 120, maximumWatts, maximumHeartRate),
        ]);

    [Fact]
    public void AnHonestPiece_RaisesNothing()
        => Assert.Empty(ResultIntegrity.SuspicionsOf(Row(2_000, 450, 260, rate: 26, strokes: 195, maximumWatts: 400, heartRate: 165, maximumHeartRate: 182)));

    [Fact]
    public void MetersWithoutTheWork_LookWrong()
        => Assert.Equal([ResultIntegrity.WattsPace], ResultIntegrity.SuspicionsOf(Row(2_000, 420, 120)));

    [Fact]
    public void FasterThanTheWorldRecord_OverTwoKilometres_LooksWrong()
        => Assert.Contains(ResultIntegrity.RecordPace, ResultIntegrity.SuspicionsOf(Row(2_000, 330, 700)));

    [Fact]
    public void MoreStrokesThanTheRateAllows_OrTooFewForTheMeters_LookWrong()
    {
        Assert.Equal([ResultIntegrity.Strokes], ResultIntegrity.SuspicionsOf(Row(2_000, 450, 260, rate: 20, strokes: 300)));
        Assert.Equal([ResultIntegrity.StrokeLength], ResultIntegrity.SuspicionsOf(Row(2_000, 450, 260, rate: 20, strokes: 60)));
    }

    [Fact]
    public void AMaximumBelowTheAverage_LooksWrong()
        => Assert.Equal([ResultIntegrity.HeartRate, ResultIntegrity.MaximumWatts], ResultIntegrity.SuspicionsOf(Row(2_000, 450, 260, maximumWatts: 200, heartRate: 170, maximumHeartRate: 150)));

    [Fact]
    public void AResultTypedInByHand_IsLeftToTheCoach()
        => Assert.Empty(ResultIntegrity.SuspicionsOf(Row(2_000, 420, 120, origin: ResultOrigin.Manual)));

    [Fact]
    public void ASuspiciousResult_IsFlaggedUntilACoachDecides_AndOutOfTheRankingsIfDisqualified()
    {
        Guid athlete = Guid.NewGuid();
        Guid coach = Guid.NewGuid();
        WorkoutResult result = WorkoutResult.Record(Guid.NewGuid(), athlete, Guid.NewGuid(), Row(2_000, 420, 120), s_start.AddHours(1), signing: ResultSigning.Missing);

        bool byOwner = result.Judge(false, athlete, null, s_start.AddHours(2));
        bool disqualified = result.Judge(false, coach, "Vatios que no cuadran", s_start.AddHours(2));
        bool countsWhenOut = result.CountsInBox;
        bool backIn = result.Judge(true, coach, null, s_start.AddHours(3));

        Assert.Equal("unsigned,watts_pace", WorkoutResult.Record(Guid.NewGuid(), athlete, Guid.NewGuid(), Row(2_000, 420, 120), s_start.AddHours(1), signing: ResultSigning.Missing).Suspicions);
        Assert.False(byOwner);
        Assert.True(disqualified);
        Assert.False(countsWhenOut);
        Assert.True(backIn);
        Assert.True(result.CountsInBox);
        Assert.False(result.NeedsCoachLook);
    }
}

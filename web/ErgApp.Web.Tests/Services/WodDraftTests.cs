using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Domain.Workouts;
using ErgApp.Web.Services;
using ErgApp.Web.Tests.Support;

namespace ErgApp.Web.Tests.Services;

public sealed class WodDraftTests
{
    [Fact]
    public void BlocksWithTheirRounds_AreSpreadOut_AsThePhoneSendsAWod()
    {
        using Panel panel = new();
        WodDraft draft = WodDraft.ForDay(new DateOnly(2026, 12, 5));
        draft.Title = "  Bici, remo y ski ";
        draft.AddMachine(ResultMachines.Bike, 1000);
        draft.AddBlock();
        draft.AddMachine(ResultMachines.Row, 500);
        draft.AddMachine(ResultMachines.Ski, 500);
        draft.Blocks[1].Rounds = 2;
        draft.Blocks[1].Segments[0].Guide = SegmentDraft.GuideWatts;
        draft.Blocks[1].Segments[0].GuideValue = "200";
        draft.Blocks[1].Segments[0].GuideMargin = "5";
        draft.AddBlock();
        draft.AddMachine(ResultMachines.Bike, 1000);

        Assert.True(draft.TryBuild(out WodRequest? request, out string? problem), problem);

        Assert.Equal(("Bici, remo y ski", 6, WodKinds.Daily), (request!.Title, request.Segments.Count, request.Kind));
        Assert.Equal(
            [ResultMachines.Bike, ResultMachines.Row, ResultMachines.Ski, ResultMachines.Row, ResultMachines.Ski, ResultMachines.Bike],
            request.Segments.Select(segment => segment.Machine));
        Assert.Equal((PowerKinds.Watts, 200, 5), (request.Segments[3].PowerKind, request.Segments[3].PowerValue, request.Segments[3].PowerMarginPercent));
        Assert.Equal(6, draft.SegmentCount);
        Assert.Null(request.OpensAt);
    }

    [Fact]
    public void ABlocksRounds_GoFromOneToAHundred()
    {
        using Panel panel = new();
        WodDraft draft = new() { Title = "Muchas" };
        draft.AddMachine(ResultMachines.Row, 250);
        draft.Blocks[0].Rounds = 101;

        Assert.False(draft.TryBuild(out _, out string? problem));
        Assert.Equal("Las vueltas van de 1 a 100.", problem);
    }

    [Fact]
    public void WhatTheServerAnswered_ComesBackIntoTheEditorAsItWas()
    {
        using Panel panel = new();
        WodResponse wod = Make.Wod(segments:
        [
            new WodSegmentDto(ResultMachines.Ski, null, ResultTargets.Time, 120_000, RestAfterMs: 30_000, TargetStrokeRate: 30, StrokeRateCap: 36, PaceKind: PaceKinds.FromBest2K, PaceMs: 5_000, PaceMarginMs: 2_000),
            new WodSegmentDto(null, "Toes to bar", ResultTargets.Repetitions, 12, Note: "Estrictos"),
        ]);

        WodDraft draft = WodDraft.From(wod);
        Assert.True(draft.TryBuild(out WodRequest? request, out _));

        Assert.Equal(wod.Segments, request!.Segments);
        BlockDraft opened = Assert.Single(draft.Blocks);
        Assert.Equal(1, opened.Rounds);
        Assert.Equal((SegmentDraft.GuideBest2K, "+5", "2:00", "0:30"), (draft.Blocks[0].Segments[0].Guide, draft.Blocks[0].Segments[0].GuideValue, draft.Blocks[0].Segments[0].Value, draft.Blocks[0].Segments[0].Rest));
    }

    [Theory]
    [InlineData("", "Ponle un título.")]
    [InlineData("WOD", "Tramo 1: escribe un número entero mayor que cero.")]
    public void WhatIsWrong_IsSaidBeforeSending(string title, string expected)
    {
        using Panel panel = new();
        WodDraft draft = new() { Title = title };
        draft.AddMachine(ResultMachines.Row, 500);
        draft.Blocks[0].Segments[0].Value = "quinientos";

        Assert.False(draft.TryBuild(out _, out string? problem));
        Assert.Equal(expected, problem);
    }

    [Fact]
    public void AnAmrap_NeedsItsMinutes_AndAWindowMustCloseAfterItOpens()
    {
        using Panel panel = new();
        WodDraft amrap = new() { Title = "AMRAP", Scoring = ResultScorings.Amrap };
        amrap.AddMachine(ResultMachines.Bike, 1000);
        WodDraft window = new() { Title = "Ventana", AllDay = false, OpensAt = new DateTime(2026, 12, 5, 10, 0, 0), ClosesAt = new DateTime(2026, 12, 5, 9, 0, 0) };
        window.AddMachine(ResultMachines.Bike, 1000);

        Assert.False(amrap.TryBuild(out _, out string? amrapProblem));
        Assert.False(window.TryBuild(out _, out string? windowProblem));
        Assert.Equal("Un AMRAP necesita sus minutos (m:ss).", amrapProblem);
        Assert.Equal("El cierre tiene que ser después de la apertura.", windowProblem);
    }

    [Fact]
    public void SegmentsAndBlocks_MoveDuplicateAndGo_WithinTheirLimits()
    {
        WodDraft draft = new();
        draft.AddMachine(ResultMachines.Row, 500);
        draft.AddMachine(ResultMachines.Ski, 250);
        draft.Move(0, 0, -1);
        draft.Move(0, 1, -1);
        draft.Duplicate(0, 0);
        draft.AddBlock();
        draft.AddMachine(ResultMachines.Bike, 1000);
        draft.Blocks[1].Rounds = 3;
        draft.DuplicateBlock(1);
        draft.MoveBlock(0, 1);

        Assert.Equal([ResultMachines.Bike, ResultMachines.Ski, ResultMachines.Ski, ResultMachines.Row, ResultMachines.Bike], draft.Blocks.SelectMany(block => block.Segments).Select(segment => segment.Machine));
        Assert.Equal(3 + 3 + 3, draft.SegmentCount);
        Assert.NotSame(draft.Blocks[0], draft.Blocks[2]);
        Assert.NotSame(draft.Blocks[0].Segments[0], draft.Blocks[2].Segments[0]);

        draft.Remove(0, 0);
        Assert.Equal(2, draft.Blocks.Count);
        draft.RemoveBlock(1);
        draft.Remove(0, 0);
        draft.Remove(0, 0);
        draft.Remove(0, 0);
        Assert.Single(draft.Blocks);
        Assert.Equal(0, draft.SegmentCount);
    }

    [Fact]
    public void AMovementOfTheCatalogue_IsMeasuredItsOwnWay()
    {
        SegmentDraft running = new() { Kind = SegmentDraft.MovementKind, Movement = Movements.Run };
        SegmentDraft byHand = new() { Kind = SegmentDraft.MovementKind, Movement = string.Empty, ActivityName = "Toes to bar" };

        Assert.Equal([ResultTargets.Meters], running.Targets);
        Assert.Contains(ResultTargets.Repetitions, byHand.Targets);
    }
}

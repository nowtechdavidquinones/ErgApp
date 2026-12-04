using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Domain.Workouts;
using ErgApp.Web.Services;
using ErgApp.Web.Tests.Support;

namespace ErgApp.Web.Tests.Services;

public sealed class WodDraftTests
{
    [Fact]
    public void AWodWrittenInThePanel_BecomesTheSameRequestTheAppSends()
    {
        using Panel panel = new();
        WodDraft draft = WodDraft.ForDay(new DateOnly(2026, 12, 5));
        draft.Title = "  Web 3 vueltas ";
        draft.AddMachine(ResultMachines.Row, 500);
        draft.Segments[0].Guide = SegmentDraft.GuideWatts;
        draft.Segments[0].GuideValue = "200";
        draft.Segments[0].GuideMargin = "5";
        draft.AddMovement();
        draft.Segments[1].Movement = Movements.All.First(movement => movement.Measure == MovementMeasure.Repetitions).Code;
        draft.Segments[1].Target = ResultTargets.Repetitions;
        draft.Segments[1].Value = "15";

        Assert.True(draft.RepeatAll(3));
        Assert.True(draft.TryBuild(out WodRequest? request, out string? problem), problem);

        Assert.Equal(("Web 3 vueltas", 6, WodKinds.Daily), (request!.Title, request.Segments.Count, request.Kind));
        Assert.Equal((PowerKinds.Watts, 200, 5), (request.Segments[0].PowerKind, request.Segments[0].PowerValue, request.Segments[0].PowerMarginPercent));
        Assert.Equal(request.Segments[1], request.Segments[3]);
        Assert.Null(request.OpensAt);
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
        Assert.Equal((SegmentDraft.GuideBest2K, "+5", "2:00", "0:30"), (draft.Segments[0].Guide, draft.Segments[0].GuideValue, draft.Segments[0].Value, draft.Segments[0].Rest));
    }

    [Theory]
    [InlineData("", "Ponle un título.")]
    [InlineData("WOD", "Tramo 1: escribe un número entero mayor que cero.")]
    public void WhatIsWrong_IsSaidBeforeSending(string title, string expected)
    {
        using Panel panel = new();
        WodDraft draft = new() { Title = title };
        draft.AddMachine(ResultMachines.Row, 500);
        draft.Segments[0].Value = "quinientos";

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
    public void Segments_MoveDuplicateAndRepeat_WithinTheirLimits()
    {
        WodDraft draft = new();
        draft.AddMachine(ResultMachines.Row, 500);
        draft.AddMachine(ResultMachines.Ski, 250);
        draft.Move(0, -1);
        draft.Move(1, -1);
        draft.Duplicate(0);

        Assert.Equal([ResultMachines.Ski, ResultMachines.Ski, ResultMachines.Row], draft.Segments.Select(segment => segment.Machine));
        Assert.False(draft.RepeatAll(21));
        Assert.Equal(3, draft.Segments.Count);
        Assert.NotSame(draft.Segments[0], draft.Segments[1]);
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

using ErgApp.Contracts.V1.Plans;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Web.Features.Plans;
using ErgApp.Web.Tests.Support;

namespace ErgApp.Web.Tests.Features;

public sealed class PlansTests
{
    [Fact]
    public void APlan_IsSentWeekByWeek_EachSessionAsAWodsWorkout_RoundsSpreadOut()
    {
        using Panel panel = new();
        PlanDraft draft = new() { Name = " Base 4 semanas ", Weeks = 4 };
        SessionDraft wednesday = draft.Add(2, 3);
        wednesday.Workout.Title = "Intervalos";
        wednesday.Workout.Blocks[0].Rounds = 3;
        draft.Add(1, 1).Workout.Title = "Rodaje";

        Assert.True(draft.TryBuild(out PlanRequest? request, out string? problem), problem);
        Assert.Equal(("Base 4 semanas", 4), (request!.Name, request.Weeks));
        Assert.Equal([(1, 1, "Rodaje", 1), (2, 3, "Intervalos", 3)], request.Sessions.Select(session => (session.Week, session.Day, session.Title, session.Segments.Count)));
        Assert.Equal((ResultMachines.Row, 2000), (request.Sessions[0].Segments[0].Machine, request.Sessions[0].Segments[0].TargetValue));
    }

    [Fact]
    public void AWeek_IsCopiedOntoTheNext_ReplacingIt_AndASessionIsDuplicatedToTheNextDay_IfThereIsRoom()
    {
        using Panel panel = new();
        PlanDraft draft = new() { Name = "Plan", Weeks = 2 };
        draft.Add(1, 1).Workout.Title = "Lunes";
        SessionDraft sunday = draft.Add(1, 7);
        draft.Add(2, 4).Workout.Title = "Se va";

        int copied = draft.CopyWeekToNext(1);
        sunday.Workout.Title = "Domingo cambiado";
        SessionDraft? monday = draft.DuplicateToNextDay(sunday);
        SessionDraft? noRoom = draft.DuplicateToNextDay(draft.On(2, 7).Single());

        Assert.Equal(2, copied);
        Assert.Equal(["Lunes", "Domingo cambiado"], draft.On(2, 1).Select(session => session.Workout.Title));
        Assert.Empty(draft.On(2, 4));
        Assert.NotEqual("Domingo cambiado", draft.On(2, 7).Single().Workout.Title);
        Assert.Equal((2, 1), (monday!.Week, monday.Day));
        Assert.Null(noRoom);
        Assert.True(draft.IsFull(2, 1));
    }

    [Fact]
    public void NoName_SessionsPastTheEnd_OrAWrongSession_AreSaidBeforeSending()
    {
        using Panel panel = new();
        PlanDraft unnamed = new() { Name = " " };
        PlanDraft shortened = new() { Name = "Plan", Weeks = 3 };
        shortened.Add(3, 2);
        shortened.Weeks = 2;
        PlanDraft wrong = new() { Name = "Plan", Weeks = 1 };
        wrong.Add(1, 2).Workout.Title = string.Empty;

        Assert.False(unnamed.TryBuild(out _, out string? noName));
        Assert.False(shortened.TryBuild(out _, out string? pastEnd));
        Assert.False(wrong.TryBuild(out _, out string? badSession));
        Assert.Equal("Ponle un nombre al plan.", noName);
        Assert.Equal("Hay sesiones después de la semana 2: quítalas o añade semanas.", pastEnd);
        Assert.StartsWith("Semana 1, martes:", badSession, StringComparison.Ordinal);
    }

    [Fact]
    public void ASavedPlan_OpensWithItsSessions_AsOneBlockEach()
    {
        using Panel panel = new();
        PlanResponse plan = new(Guid.NewGuid(), Panel.BoxId, "Base", null, 2,
            [new PlanSessionDto(1, 5, "Viernes 5k", "Suave", ResultScorings.ForTime, true, null, [new WodSegmentDto(ResultMachines.Ski, null, ResultTargets.Meters, 5000, TargetStrokeRate: 24)])],
            1, null, null, DateTimeOffset.Now, []);

        PlanDraft draft = PlanDraft.From(plan);

        SessionDraft friday = Assert.Single(draft.Sessions);
        Assert.Equal((1, 5, "Viernes 5k", "Suave"), (friday.Week, friday.Day, friday.Workout.Title, friday.Workout.Description));
        Assert.Equal(("5000", "24"), (friday.Workout.Blocks[0].Segments[0].Value, friday.Workout.Blocks[0].Segments[0].StrokeRate));
    }
}

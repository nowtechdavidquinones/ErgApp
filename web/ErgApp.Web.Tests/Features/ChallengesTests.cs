using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Challenges;
using ErgApp.Contracts.V1.Results;
using ErgApp.Web.Features.Challenges;
using ErgApp.Web.Tests.Support;

namespace ErgApp.Web.Tests.Features;

public sealed class ChallengesTests
{
    [Fact]
    public void AChallenge_IsTheRequestTheAppSends_WithATimeGoalInHours()
    {
        using Panel panel = new();
        ChallengeDraft draft = new() { Name = " Diciembre ", Metric = ChallengeMetrics.Time, Goal = "1,5" };
        draft.Toggle(ResultMachines.Ski);
        draft.ThisMonth();

        Assert.True(draft.TryBuild(out ChallengeRequest? request, out string? problem), problem);
        Assert.Equal(("Diciembre", 5_400_000L), (request!.Name, request.Goal!.Value));
        Assert.Equal([ResultMachines.Row, ResultMachines.Bike], request.Machines);
        Assert.Equal(1, request.FirstDay.Day);
        Assert.Equal(request.FirstDay.AddMonths(1).AddDays(-1), request.LastDay);
    }

    [Theory]
    [InlineData("", "meters", "500", "Ponle un nombre al reto.")]
    [InlineData("Reto", "meters", "-5", "El objetivo tiene que ser un número mayor que cero.")]
    public void WhatIsWrong_IsSaidBeforeSending(string name, string metric, string goal, string expected)
    {
        using Panel panel = new();
        ChallengeDraft draft = new() { Name = name, Metric = metric, Goal = goal };

        Assert.False(draft.TryBuild(out _, out string? problem));
        Assert.Equal(expected, problem);
    }

    [Fact]
    public void NoMachines_OrAnEndBeforeTheStart_IsNoChallenge()
    {
        using Panel panel = new();
        ChallengeDraft machines = new() { Name = "Sin máquinas" };
        machines.Machines.Clear();
        ChallengeDraft backwards = new() { Name = "Al revés", FirstDay = new DateOnly(2026, 12, 10), LastDay = new DateOnly(2026, 12, 1) };

        Assert.False(machines.TryBuild(out _, out string? noMachine));
        Assert.False(backwards.TryBuild(out _, out string? noDays));
        Assert.Equal("Elige al menos una máquina.", noMachine);
        Assert.Equal("El último día no puede ser antes del primero.", noDays);
    }

    [Fact]
    public void ASavedChallenge_ComesBackIntoTheForm_AndTotalsAreWrittenInItsUnit()
    {
        using Panel panel = new();
        ChallengeResponse saved = new(Guid.NewGuid(), Panel.BoxId, "Horas", null, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), ChallengeMetrics.Time, [ResultMachines.Bike], 7_200_000);

        ChallengeDraft draft = ChallengeDraft.From(saved);

        Assert.Equal(("2", true, 1), (draft.Goal, draft.HasStarted, draft.Machines.Count));
        Assert.Equal("1:01:01", ChallengeDraft.Total(3_661_000, ChallengeMetrics.Time));
        Assert.Equal("12.500 m", ChallengeDraft.Total(12_500, ChallengeMetrics.Meters));
    }

    [Fact]
    public async Task Challenges_AreSavedDeletedAndRanked_ThroughTheBoxsPaths()
    {
        using Panel panel = new();
        ChallengeResponse december = new(Guid.NewGuid(), Panel.BoxId, "Diciembre", null, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), ChallengeMetrics.Meters, [ResultMachines.Row], null);
        panel.Server
            .On(HttpMethod.Get, Panel.Box("challenges"), [december], ContractsJsonContext.Default.IReadOnlyListChallengeResponse)
            .On(HttpMethod.Post, Panel.Box("challenges"), december, ContractsJsonContext.Default.ChallengeResponse)
            .Empty(HttpMethod.Delete, Panel.Box($"challenges/{december.Id}"))
            .On(HttpMethod.Get, Panel.Box($"challenges/{december.Id}/ranking?sex=female"), new ChallengeRankingResponse(december, [new ChallengeRankingRowResponse(1, Guid.NewGuid(), "Ana", "female", null, null, 42_000, 9)], new ChallengeMineResponse(null, 0, [], 0), 27), ContractsJsonContext.Default.ChallengeRankingResponse);
        ChallengesDesk desk = new(panel.Api, panel.Session);

        await desk.LoadAsync();
        bool saved = await desk.SaveAsync(new ChallengeDraft { Name = "Nuevo" });
        desk.Sex = "female";
        await desk.RankingAsync(december.Id);
        await desk.DeleteAsync(december);

        Assert.True(saved);
        Assert.Equal(42_000, Assert.Single(desk.Ranking!.Rows).Total);
        Assert.Empty(desk.Challenges);
    }
}

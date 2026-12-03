using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Athletes;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Inbox;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;
using ErgApp.Server.Tests.Notifications;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErgApp.Server.Tests.Api;

public sealed class WodApiTests
{
    /// <summary>Today in the box, on a clock in the middle of its day.</summary>
    private static readonly DateOnly s_today = DaytimeZone.Today;

    private static WodRequest TwoK(DateOnly day) => new(day, "2000 m", null, ResultScorings.ForTime, true, null,
        [new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 2000)]);

    private static WodRequest Ladder(DateOnly day) => new(day, "Escalera 3 máquinas", "Ritmo de 2k", ResultScorings.ForTime, true, null,
    [
        new WodSegmentDto(ResultMachines.Ski, null, ResultTargets.Meters, 500, Note: "Brazos largos"),
        new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500, TargetStrokeRate: 26),
        new WodSegmentDto(ResultMachines.Bike, null, ResultTargets.Meters, 1000),
    ]);

    [Fact]
    public async Task ACoachPlansTheWod_ItsMembersSeeIt_AndAnAthleteCannotPlanOne()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);

        HttpResponseMessage byAthlete = await Client(server, box.Athlete).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", Ladder(s_today), ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage bad = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", Ladder(s_today) with { Segments = [] }, ContractsJsonContext.Default.WodRequest);
        WodResponse wod = await CreateAsync(server, box);
        IReadOnlyList<WodResponse>? today = await Client(server, box.Athlete).GetFromJsonAsync($"/v1/boxes/{box.Id}/wods", ContractsJsonContext.Default.IReadOnlyListWodResponse);

        Assert.Equal(HttpStatusCode.Forbidden, byAthlete.StatusCode);
        Assert.Equal(ErrorCodes.InvalidWod, await ApiClient.CodeOfAsync(bad));
        Assert.Equal(wod.Id, Assert.Single(today!).Id);
        Assert.Equal(("Brazos largos", 26), (wod.Segments[0].Note, wod.Segments[1].TargetStrokeRate));
    }

    [Fact]
    public async Task ATargetPace_TravelsWithTheWod_AndAnImpossibleOneIsRefused()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodRequest ladder = Ladder(s_today);
        WodRequest paced = ladder with { Segments = [ladder.Segments[0] with { PaceKind = PaceKinds.FromBest2K, PaceMs = 4_000 }, ladder.Segments[1] with { PaceKind = PaceKinds.Fixed, PaceMs = 112_500, PaceMarginMs = 3_000 }, ladder.Segments[2]] };

        HttpResponseMessage impossible = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", ladder with { Segments = [ladder.Segments[0] with { PaceKind = "sprint", PaceMs = 100_000 }] }, ContractsJsonContext.Default.WodRequest);
        WodResponse wod = await CreateAsync(server, box, paced);
        WodResponse seen = Assert.Single((await Client(server, box.Athlete).GetFromJsonAsync($"/v1/boxes/{box.Id}/wods", ContractsJsonContext.Default.IReadOnlyListWodResponse))!);

        Assert.Equal(ErrorCodes.InvalidWod, await ApiClient.CodeOfAsync(impossible));
        Assert.Equal((PaceKinds.FromBest2K, 4_000, 2_000), (seen.Segments[0].PaceKind, seen.Segments[0].PaceMs, seen.Segments[0].PaceMarginMs));
        Assert.Equal((PaceKinds.Fixed, 112_500, 3_000), (seen.Segments[1].PaceKind, seen.Segments[1].PaceMs, seen.Segments[1].PaceMarginMs));
        Assert.Null(seen.Segments[2].PaceKind);
        Assert.Equal(wod.Id, seen.Id);
    }

    [Fact]
    public async Task ATargetPower_TravelsWithTheWod_AndAnImpossibleOneIsRefused()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodRequest ladder = Ladder(s_today);
        WodRequest powered = ladder with { Segments = [ladder.Segments[0], ladder.Segments[1] with { PowerKind = PowerKinds.Watts, PowerValue = 220, PowerMarginPercent = 8 }, ladder.Segments[2] with { PowerKind = PowerKinds.FromFtp, PowerValue = 85 }] };

        HttpResponseMessage impossible = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", ladder with { Segments = [ladder.Segments[0] with { PowerKind = "sprint", PowerValue = 300 }] }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage both = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", ladder with { Segments = [ladder.Segments[0] with { PowerKind = PowerKinds.Watts, PowerValue = 300, PaceKind = PaceKinds.Fixed, PaceMs = 110_000 }] }, ContractsJsonContext.Default.WodRequest);
        await CreateAsync(server, box, powered);
        WodResponse seen = Assert.Single((await Client(server, box.Athlete).GetFromJsonAsync($"/v1/boxes/{box.Id}/wods", ContractsJsonContext.Default.IReadOnlyListWodResponse))!);

        Assert.Equal(ErrorCodes.InvalidWod, await ApiClient.CodeOfAsync(impossible));
        Assert.Equal(ErrorCodes.InvalidWod, await ApiClient.CodeOfAsync(both));
        Assert.Equal((null, null, null), (seen.Segments[0].PowerKind, seen.Segments[0].PowerValue, seen.Segments[0].PowerMarginPercent));
        Assert.Equal((PowerKinds.Watts, 220, 8), (seen.Segments[1].PowerKind, seen.Segments[1].PowerValue, seen.Segments[1].PowerMarginPercent));
        Assert.Equal((PowerKinds.FromFtp, 85, 5), (seen.Segments[2].PowerKind, seen.Segments[2].PowerValue, seen.Segments[2].PowerMarginPercent));
    }

    [Fact]
    public async Task AWodFromAnOlderApp_WithoutTheFieldsAddedSince_IsPlannedAsBefore()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        string day = s_today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        string json = "{\"day\":\"" + day + "\",\"title\":\"2000 m\",\"description\":null,\"scoring\":\"for_time\",\"transitionsIncluded\":true,\"timeCapMs\":null," +
            "\"segments\":[{\"machine\":\"row\",\"activity\":null,\"target\":\"meters\",\"targetValue\":2000,\"targetStrokeRate\":24}]}";
        using StringContent content = new(json, System.Text.Encoding.UTF8, "application/json");

        HttpResponseMessage response = await Client(server, box.Coach).PostAsync(new Uri($"/v1/boxes/{box.Id}/wods", UriKind.Relative), content);
        WodResponse saved = (await response.Content.ReadFromJsonAsync(ContractsJsonContext.Default.WodResponse))!;

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal((24, null, null, null), (saved.Segments.Single().TargetStrokeRate, saved.Segments.Single().PaceKind, saved.Segments.Single().PowerKind, saved.Segments.Single().PowerValue));
    }

    [Fact]
    public async Task OnlyAResultThatFollowsThePlan_OnTheWodsDays_CountsForIt()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = await CreateAsync(server, box);
        UploadResultRequest done = Result(box.Id, wod.Id, DateTimeOffset.UtcNow.AddMinutes(-30), 420);

        HttpResponseMessage otherPlan = await Upload(server, box.Athlete, done with { Id = Guid.NewGuid(), Segments = [done.Segments[0] with { TargetValue = 400, Meters = 400 }, done.Segments[1], done.Segments[2]] });
        HttpResponseMessage tooEarly = await Upload(server, box.Athlete, Result(box.Id, wod.Id, DateTimeOffset.UtcNow.AddDays(-1), 420));
        HttpResponseMessage notShared = await Upload(server, box.Athlete, done with { Id = Guid.NewGuid(), BoxId = null });
        HttpResponseMessage good = await Upload(server, box.Athlete, done);

        Assert.Contains("wod_plan", await otherPlan.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains("wod_closed", await tooEarly.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains("\"wod\"", await notShared.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Created, good.StatusCode);
    }

    [Fact]
    public async Task TheRanking_TakesEachOnesBest_SharesTies_AndFiltersLikeConcept2()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = await CreateAsync(server, box);
        await Profile(server, box.Athlete, new AthleteProfileDto(Sexes.Female, 1990, WeightClasses.Light));
        await Profile(server, box.Coach, new AthleteProfileDto(Sexes.Male, 1980, WeightClasses.Heavy));
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-60);
        await Upload(server, box.Athlete, Result(box.Id, wod.Id, at, 430));
        await Upload(server, box.Athlete, Result(box.Id, wod.Id, at.AddMinutes(10), 415));
        await Upload(server, box.Coach, Result(box.Id, wod.Id, at.AddMinutes(20), 415));

        WodRankingResponse all = await RankingAsync(server, box, wod.Id, "");
        WodRankingResponse women = await RankingAsync(server, box, wod.Id, "?sex=female");
        WodRankingResponse forties = await RankingAsync(server, box, wod.Id, $"?age={Uri.EscapeDataString(AgeGroupCodes.From40To49)}&weight=heavy");
        HttpResponseMessage nonsense = await Client(server, box.Athlete).GetAsync(new Uri($"/v1/boxes/{box.Id}/wods/{wod.Id}/ranking?sex=robot", UriKind.Relative));

        Assert.Equal([(1, "Ana", Sexes.Female, AgeGroupCodes.From30To39), (1, "Ana", Sexes.Male, AgeGroupCodes.From40To49)],
            all.Rows.Select(row => (row.Position, row.DisplayName, row.Sex!, row.AgeGroup!)));
        Assert.Equal(415_000, all.Mine!.TotalTimeMs);
        Assert.Equal(Sexes.Female, Assert.Single(women.Rows).Sex);
        Assert.Equal(Sexes.Male, Assert.Single(forties.Rows).Sex);
        Assert.Equal(ErrorCodes.InvalidFilter, await ApiClient.CodeOfAsync(nonsense));
    }

    [Fact]
    public async Task ABox_ChoosesItsOwnAgeGroups_AndItsRankingsGroupAndFilterByThem()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        string path = $"/v1/boxes/{box.Id}/age-groups";
        HttpResponseMessage byCoach = await Client(server, box.Coach).PutAsJsonAsync(path, new AgeGroupsRequest([20, 30, 40, 50, 60]), ContractsJsonContext.Default.AgeGroupsRequest);
        HttpResponseMessage backwards = await Client(server, box.Manager).PutAsJsonAsync(path, new AgeGroupsRequest([40, 30]), ContractsJsonContext.Default.AgeGroupsRequest);
        HttpResponseMessage chosen = await Client(server, box.Manager).PutAsJsonAsync(path, new AgeGroupsRequest([20, 30, 40, 50, 60]), ContractsJsonContext.Default.AgeGroupsRequest);
        WodResponse wod = await CreateAsync(server, box);
        await Profile(server, box.Athlete, new AthleteProfileDto(Sexes.Female, s_today.Year - 31, WeightClasses.Light));
        await Profile(server, box.Coach, new AthleteProfileDto(Sexes.Male, s_today.Year - 19, WeightClasses.Heavy));
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-60);
        await Upload(server, box.Athlete, Result(box.Id, wod.Id, at, 430));
        await Upload(server, box.Coach, Result(box.Id, wod.Id, at.AddMinutes(10), 415));

        WodRankingResponse all = await RankingAsync(server, box, wod.Id, "");
        WodRankingResponse young = await RankingAsync(server, box, wod.Id, "?age=u20");
        BoxResponse seen = (await Client(server, box.Athlete).GetFromJsonAsync($"/v1/boxes/{box.Id}", ContractsJsonContext.Default.BoxResponse))!;

        Assert.Equal(HttpStatusCode.Forbidden, byCoach.StatusCode);
        Assert.Equal(ErrorCodes.InvalidAgeGroups, await ApiClient.CodeOfAsync(backwards));
        Assert.Equal(HttpStatusCode.NoContent, chosen.StatusCode);
        Assert.Equal(["u20", "20-29", "30-39", "40-49", "50-59", "60+"], all.AgeGroups!);
        Assert.Equal(["u20", "30-39"], all.Rows.Select(row => row.AgeGroup!));
        Assert.Equal("u20", Assert.Single(young.Rows).AgeGroup);
        Assert.Equal([20, 30, 40, 50, 60], seen.AgeLimits!);
    }

    [Fact]
    public async Task AManualResult_EntersTheRanking_OnceACoachApprovesIt()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = await CreateAsync(server, box, TwoK(s_today));
        UploadResultRequest manual = TypedTwoK(box.Id, wod.Id, DateTimeOffset.UtcNow.AddMinutes(-30), 400);
        await Upload(server, box.Athlete, manual);

        WodRankingResponse before = await RankingAsync(server, box, wod.Id, "");
        await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/results/{manual.Id}/review", new ReviewResultRequest(true, null), ContractsJsonContext.Default.ReviewResultRequest);
        WodRankingResponse after = await RankingAsync(server, box, wod.Id, "?origin=manual");

        Assert.Empty(before.Rows);
        Assert.Equal(ResultOrigins.Manual, Assert.Single(after.Rows).Origin);
    }

    [Fact]
    public async Task AResultTypedInByHand_CountsOnlyForAWodOfASinglePieceOnOneMachine()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse ladder = await CreateAsync(server, box);
        WodResponse twoK = await CreateAsync(server, box, TwoK(s_today) with { Kind = WodKinds.Extra });
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-30);

        HttpResponseMessage forLadder = await Upload(server, box.Athlete, Result(box.Id, ladder.Id, at, 420) with { Origin = ResultOrigins.Manual });
        HttpResponseMessage forTwoK = await Upload(server, box.Athlete, TypedTwoK(box.Id, twoK.Id, at, 420));

        Assert.Equal(ErrorCodes.InvalidResult, await ApiClient.CodeOfAsync(forLadder));
        Assert.Contains("wod_manual", await forLadder.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Created, forTwoK.StatusCode);
    }

    [Fact]
    public async Task OnceSomebodyDidIt_ThePlanCannotChange_ButTheWodCanBeRemoved()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = await CreateAsync(server, box);
        UploadResultRequest done = Result(box.Id, wod.Id, DateTimeOffset.UtcNow.AddMinutes(-30), 420);
        await Upload(server, box.Athlete, done);
        HttpClient coach = Client(server, box.Coach);

        HttpResponseMessage newTitle = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/wods/{wod.Id}", Ladder(s_today) with { Title = "Escalera corta" }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage newPlan = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/wods/{wod.Id}", Ladder(s_today) with { Segments = [.. Ladder(s_today).Segments.Take(2)] }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage removed = await coach.DeleteAsync(new Uri($"/v1/boxes/{box.Id}/wods/{wod.Id}", UriKind.Relative));
        ResultResponse? result = await Client(server, box.Athlete).GetFromJsonAsync($"/v1/results/{done.Id}", ContractsJsonContext.Default.ResultResponse);

        Assert.Equal(HttpStatusCode.OK, newTitle.StatusCode);
        Assert.Equal(ErrorCodes.WodHasResults, await ApiClient.CodeOfAsync(newPlan));
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal((box.Id, (Guid?)null), (result!.Summary.BoxId!.Value, result.Summary.WodId));
    }

    [Fact]
    public async Task AWodForAClass_CountsOnlyDuringItsWindow_WhichCanBeExtendedButNotCutUnderSomebodysResult()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        DateTimeOffset classStarts = DateTimeOffset.UtcNow.AddHours(-1);
        HttpClient coach = Client(server, box.Coach);
        HttpResponseMessage tooShort = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", Ladder(s_today) with { OpensAt = classStarts, ClosesAt = classStarts.AddMinutes(5) }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage half = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", Ladder(s_today) with { OpensAt = classStarts }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage created = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", Ladder(s_today) with { OpensAt = classStarts, ClosesAt = classStarts.AddMinutes(90) }, ContractsJsonContext.Default.WodRequest);
        WodResponse wod = (await created.Content.ReadFromJsonAsync(ContractsJsonContext.Default.WodResponse))!;

        HttpResponseMessage inClass = await Upload(server, box.Athlete, Result(box.Id, wod.Id, classStarts.AddMinutes(10), 420));
        HttpResponseMessage beforeClass = await Upload(server, box.Coach, Result(box.Id, wod.Id, classStarts.AddMinutes(-20), 420));
        HttpResponseMessage cut = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/wods/{wod.Id}", Ladder(s_today) with { OpensAt = classStarts.AddMinutes(30), ClosesAt = classStarts.AddMinutes(90) }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage extended = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/wods/{wod.Id}", Ladder(s_today) with { OpensAt = classStarts, ClosesAt = classStarts.AddDays(1) }, ContractsJsonContext.Default.WodRequest);

        Assert.Contains("window", await tooShort.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains("window", await half.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal((classStarts.ToUnixTimeSeconds(), classStarts.AddMinutes(90).ToUnixTimeSeconds()), (wod.OpensAt.ToUnixTimeSeconds(), wod.ClosesAt.ToUnixTimeSeconds()));
        Assert.Equal(HttpStatusCode.Created, inClass.StatusCode);
        Assert.Contains("wod_closed", await beforeClass.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(ErrorCodes.WodHasResults, await ApiClient.CodeOfAsync(cut));
        Assert.Equal(HttpStatusCode.OK, extended.StatusCode);
    }

    [Fact]
    public async Task ABoxHasOneDailyWodADay_AndAnyExtras_TheDailyListedFirst()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        HttpClient coach = Client(server, box.Coach);

        HttpResponseMessage extra = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", Ladder(s_today) with { Title = "Extra de bici", Kind = WodKinds.Extra }, ContractsJsonContext.Default.WodRequest);
        WodResponse daily = await CreateAsync(server, box);
        HttpResponseMessage secondDaily = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", Ladder(s_today), ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage unknownKind = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", Ladder(s_today) with { Kind = "weekly" }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage tomorrowsDaily = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", Ladder(s_today.AddDays(1)), ContractsJsonContext.Default.WodRequest);
        IReadOnlyList<WodResponse>? today = await Client(server, box.Athlete).GetFromJsonAsync($"/v1/boxes/{box.Id}/wods", ContractsJsonContext.Default.IReadOnlyListWodResponse);

        Assert.Equal(HttpStatusCode.Created, extra.StatusCode);
        Assert.Equal((WodKinds.Daily, WodAttemptRules.Best), (daily.Kind, daily.Attempts));
        Assert.Contains("daily_taken", await secondDaily.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Contains("kind", await unknownKind.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Created, tomorrowsDaily.StatusCode);
        Assert.Equal([WodKinds.Daily, WodKinds.Extra], today!.Select(wod => wod.Kind));
    }

    [Fact]
    public async Task AnAthleteSeesOnlyTheWodsOpenRightNow()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        HttpClient coach = Client(server, box.Coach);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        WodResponse daily = await CreateAsync(server, box);
        await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", Ladder(s_today.AddDays(1)), ContractsJsonContext.Default.WodRequest);
        await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", Ladder(s_today) with { Kind = WodKinds.Extra, Title = "Clase pasada", OpensAt = now.AddHours(-3), ClosesAt = now.AddHours(-2) }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage weekend = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", Ladder(s_today.AddDays(-1)) with { Kind = WodKinds.Extra, Title = "Fin de semana", OpensAt = now.AddDays(-1), ClosesAt = now.AddDays(1) }, ContractsJsonContext.Default.WodRequest);

        IReadOnlyList<WodResponse>? open = await Client(server, box.Athlete).GetFromJsonAsync($"/v1/boxes/{box.Id}/wods/open", ContractsJsonContext.Default.IReadOnlyListWodResponse);
        HttpResponseMessage stranger = await server.CreateClient().GetAsync(new Uri($"/v1/boxes/{box.Id}/wods/open", UriKind.Relative));

        Assert.Equal(HttpStatusCode.Created, weekend.StatusCode);
        Assert.Equal([daily.Id, (await weekend.Content.ReadFromJsonAsync(ContractsJsonContext.Default.WodResponse))!.Id], open!.Select(wod => wod.Id));
        Assert.Equal(HttpStatusCode.Unauthorized, stranger.StatusCode);
    }

    [Fact]
    public async Task OnceSomebodyDidIt_ItsKindAttemptsAndOpeningAreFrozen_OnlyItsTextAndALaterCloseCanChange()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        HttpClient coach = Client(server, box.Coach);
        DateTimeOffset opens = DateTimeOffset.UtcNow.AddHours(-1);
        WodRequest plan = Ladder(s_today) with { OpensAt = opens, ClosesAt = opens.AddHours(3) };
        WodResponse wod = (await (await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", plan, ContractsJsonContext.Default.WodRequest)).Content.ReadFromJsonAsync(ContractsJsonContext.Default.WodResponse))!;
        await Upload(server, box.Athlete, Result(box.Id, wod.Id, opens.AddMinutes(10), 420));

        HttpResponseMessage asExtra = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/wods/{wod.Id}", plan with { Kind = WodKinds.Extra }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage oneAttempt = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/wods/{wod.Id}", plan with { Attempts = WodAttemptRules.First }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage closesSooner = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/wods/{wod.Id}", plan with { ClosesAt = opens.AddHours(2) }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage opensLater = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/wods/{wod.Id}", plan with { OpensAt = opens.AddMinutes(5) }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage fixedText = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/wods/{wod.Id}", plan with { Description = "Ritmo de 2k, sin parar" }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage closesLater = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/wods/{wod.Id}", plan with { ClosesAt = opens.AddHours(5) }, ContractsJsonContext.Default.WodRequest);

        Assert.Equal(ErrorCodes.WodHasResults, await ApiClient.CodeOfAsync(asExtra));
        Assert.Equal(ErrorCodes.WodHasResults, await ApiClient.CodeOfAsync(oneAttempt));
        Assert.Equal(ErrorCodes.WodHasResults, await ApiClient.CodeOfAsync(closesSooner));
        Assert.Equal(ErrorCodes.WodHasResults, await ApiClient.CodeOfAsync(opensLater));
        Assert.Equal(HttpStatusCode.OK, fixedText.StatusCode);
        Assert.Equal(HttpStatusCode.OK, closesLater.StatusCode);
    }

    [Fact]
    public async Task WithOneAttempt_TheFirstResultCounts_EvenIfALaterOneIsBetter()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = (await (await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", Ladder(s_today) with { Attempts = WodAttemptRules.First }, ContractsJsonContext.Default.WodRequest)).Content.ReadFromJsonAsync(ContractsJsonContext.Default.WodResponse))!;
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-60);
        await Upload(server, box.Athlete, Result(box.Id, wod.Id, at, 430));
        await Upload(server, box.Athlete, Result(box.Id, wod.Id, at.AddMinutes(20), 400));

        WodRankingResponse ranking = await RankingAsync(server, box, wod.Id, "");

        Assert.Equal(WodAttemptRules.First, wod.Attempts);
        Assert.Equal(430_000, Assert.Single(ranking.Rows).TotalTimeMs);
    }

    [Fact]
    public async Task BoxMates_LikeAResultOnce_NeverTheirOwn_AndTheRankingCountsThem()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = await CreateAsync(server, box);
        UploadResultRequest anas = Result(box.Id, wod.Id, DateTimeOffset.UtcNow.AddMinutes(-30), 420);
        await Upload(server, box.Athlete, anas);
        HttpClient coach = Client(server, box.Coach);

        HttpResponseMessage first = await coach.PutAsync(new Uri($"/v1/results/{anas.Id}/like", UriKind.Relative), null);
        HttpResponseMessage again = await coach.PutAsync(new Uri($"/v1/results/{anas.Id}/like", UriKind.Relative), null);
        await Client(server, box.Manager).PutAsync(new Uri($"/v1/results/{anas.Id}/like", UriKind.Relative), null);
        HttpResponseMessage own = await Client(server, box.Athlete).PutAsync(new Uri($"/v1/results/{anas.Id}/like", UriKind.Relative), null);
        HttpResponseMessage stranger = await Client(server, (await server.BoxWithAdminAsync("Otro box", "otro@box.com")).Admin.AccessToken)
            .PutAsync(new Uri($"/v1/results/{anas.Id}/like", UriKind.Relative), null);
        WodRankingResponse seenByCoach = (await coach.GetFromJsonAsync($"/v1/boxes/{box.Id}/wods/{wod.Id}/ranking", ContractsJsonContext.Default.WodRankingResponse))!;
        await coach.DeleteAsync(new Uri($"/v1/results/{anas.Id}/like", UriKind.Relative));
        WodRankingResponse seenByAna = await RankingAsync(server, box, wod.Id, "");

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (first.StatusCode, again.StatusCode));
        Assert.Equal(HttpStatusCode.Forbidden, own.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, stranger.StatusCode);
        Assert.Equal((2, true), (seenByCoach.Rows[0].Likes, seenByCoach.Rows[0].LikedByMe));
        Assert.Equal((1, false), (seenByAna.Mine!.Likes, seenByAna.Mine.LikedByMe));
    }

    [Fact]
    public async Task RxRanksBeforeScaled_AndTheDivisionFilterShowsOneOfThem()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = await CreateAsync(server, box);
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-60);
        await Upload(server, box.Athlete, Result(box.Id, wod.Id, at, 430));
        await Upload(server, box.Coach, Result(box.Id, wod.Id, at, 400) with { Scaled = true });
        await Upload(server, box.Manager, Result(box.Id, wod.Id, at, 450));

        WodRankingResponse both = await RankingAsync(server, box, wod.Id, "");
        WodRankingResponse scaled = await RankingAsync(server, box, wod.Id, "?division=scaled");
        WodRankingResponse rx = await RankingAsync(server, box, wod.Id, "?division=rx");
        HttpResponseMessage unknown = await Client(server, box.Athlete).GetAsync(new Uri($"/v1/boxes/{box.Id}/wods/{wod.Id}/ranking?division=elite", UriKind.Relative));

        Assert.Equal([(1, 430_000, false), (2, 450_000, false), (3, 400_000, true)], both.Rows.Select(row => (row.Position, row.TotalTimeMs, row.Scaled)));
        Assert.Equal((1, true), (Assert.Single(scaled.Rows).Position, scaled.Rows[0].Scaled));
        Assert.Equal([430_000, 450_000], rx.Rows.Select(row => row.TotalTimeMs));
        Assert.Equal(ErrorCodes.InvalidFilter, await ApiClient.CodeOfAsync(unknown));
    }

    [Fact]
    public async Task AHiddenResult_LeavesTheRanking_ButHidingTheOnlyAttemptNeverBuysASecondOne()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        string luis = await AthleteAsync(server, box, "luis@box.com");
        WodResponse best = await CreateAsync(server, box);
        WodResponse once = await CreateAsync(server, box, Ladder(s_today) with { Kind = WodKinds.Extra, Attempts = WodAttemptRules.First });
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-60);
        UploadResultRequest fast = Result(box.Id, best.Id, at, 400);
        UploadResultRequest hiddenFromTheStart = Result(box.Id, best.Id, at.AddMinutes(5), 390) with { Hidden = true };
        UploadResultRequest first = Result(box.Id, once.Id, at, 430);
        await Upload(server, box.Athlete, fast);
        await Upload(server, box.Athlete, hiddenFromTheStart);
        await Upload(server, box.Athlete, Result(box.Id, best.Id, at.AddMinutes(10), 420));
        await Upload(server, box.Athlete, first);
        await Upload(server, box.Athlete, Result(box.Id, once.Id, at.AddMinutes(10), 410));
        HttpClient ana = Client(server, box.Athlete);

        HttpResponseMessage byLuis = await Client(server, luis).PutAsJsonAsync($"/v1/results/{fast.Id}/hidden", new HideResultRequest(true), ContractsJsonContext.Default.HideResultRequest);
        HttpResponseMessage hidden = await ana.PutAsJsonAsync($"/v1/results/{fast.Id}/hidden", new HideResultRequest(true), ContractsJsonContext.Default.HideResultRequest);
        await ana.PutAsJsonAsync($"/v1/results/{first.Id}/hidden", new HideResultRequest(true), ContractsJsonContext.Default.HideResultRequest);
        WodRankingResponse bestRanking = await RankingAsync(server, box, best.Id, "");
        WodRankingResponse onceRanking = await RankingAsync(server, box, once.Id, "");
        HttpResponseMessage seenByLuis = await Client(server, luis).GetAsync(new Uri($"/v1/results/{fast.Id}", UriKind.Relative));
        HttpResponseMessage seenByCoach = await Client(server, box.Coach).GetAsync(new Uri($"/v1/results/{fast.Id}", UriKind.Relative));
        ResultResponse mine = (await ana.GetFromJsonAsync($"/v1/results/{fast.Id}", ContractsJsonContext.Default.ResultResponse))!;

        Assert.Equal(HttpStatusCode.Forbidden, byLuis.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, hidden.StatusCode);
        Assert.Equal(420_000, Assert.Single(bestRanking.Rows).TotalTimeMs);
        Assert.Empty(onceRanking.Rows);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.OK), (seenByLuis.StatusCode, seenByCoach.StatusCode));
        Assert.True(mine.Summary.Hidden);
    }

    [Fact]
    public async Task WhileTheRankingIsHidden_AnAthleteSeesOnlyTheirOwnRow_AndTheCoachesSeeEverything()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        string luis = await AthleteAsync(server, box, "luis@box.com");
        WodResponse wod = await CreateAsync(server, box, Ladder(s_today) with { HideRanking = true });
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-60);
        UploadResultRequest anas = Result(box.Id, wod.Id, at, 400);
        await Upload(server, box.Athlete, anas);
        await Upload(server, luis, Result(box.Id, wod.Id, at, 430));

        WodRankingResponse seenByLuis = (await Client(server, luis).GetFromJsonAsync($"/v1/boxes/{box.Id}/wods/{wod.Id}/ranking", ContractsJsonContext.Default.WodRankingResponse))!;
        WodRankingResponse seenByCoach = (await Client(server, box.Coach).GetFromJsonAsync($"/v1/boxes/{box.Id}/wods/{wod.Id}/ranking", ContractsJsonContext.Default.WodRankingResponse))!;
        HttpResponseMessage anasByLuis = await Client(server, luis).GetAsync(new Uri($"/v1/results/{anas.Id}", UriKind.Relative));
        HttpResponseMessage likeByLuis = await Client(server, luis).PutAsync(new Uri($"/v1/results/{anas.Id}/like", UriKind.Relative), null);
        HttpResponseMessage boxListByLuis = await Client(server, luis).GetAsync(new Uri($"/v1/boxes/{box.Id}/results", UriKind.Relative));

        Assert.True(wod.HideRanking);
        Assert.True(seenByLuis.Hidden);
        Assert.Equal((0, 430_000), (Assert.Single(seenByLuis.Rows).Position, seenByLuis.Rows[0].TotalTimeMs));
        Assert.Equal(0, seenByLuis.Mine!.Position);
        Assert.False(seenByCoach.Hidden);
        Assert.Equal([1, 2], seenByCoach.Rows.Select(row => row.Position));
        Assert.Equal(HttpStatusCode.NotFound, anasByLuis.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, likeByLuis.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, boxListByLuis.StatusCode);
    }

    [Fact]
    public async Task APush_ReachesTheOpenPhonesInTheirLanguage_WithoutNames_AndStopsWithTheSession()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        string luis = await AthleteAsync(server, box, "luis@box.com");
        const string AnasPhone = "fcm-ana_1:APA91b-abc.def";
        HttpResponseMessage badToken = await PushAsync(server, box.Athlete, new PushDeviceRequest("no es un token!", PushPlatforms.Android, "ca"));
        HttpResponseMessage badPlatform = await PushAsync(server, box.Athlete, new PushDeviceRequest(AnasPhone, "windows", "ca"));
        HttpResponseMessage registered = await PushAsync(server, box.Athlete, new PushDeviceRequest(AnasPhone, PushPlatforms.Android, "ca"));

        WodResponse wod = await CreateAsync(server, box);
        IReadOnlyList<Pushed> toAna = await server.Pushes.WaitForAsync(AnasPhone, 1);

        HttpResponseMessage takenOver = await PushAsync(server, luis, new PushDeviceRequest(AnasPhone, PushPlatforms.Android, "es"));
        await CreateAsync(server, box, Ladder(s_today.AddDays(1)) with { Title = "Segundo" });
        IReadOnlyList<Pushed> afterTakeover = await server.Pushes.WaitForAsync(AnasPhone, 2);
        HttpResponseMessage signedOut = await Client(server, luis).PostAsync(new Uri("/v1/auth/sign-out", UriKind.Relative), null);
        await CreateAsync(server, box, Ladder(s_today.AddDays(2)) with { Title = "Tercero" });
        await Task.Delay(500);

        Assert.Equal(ErrorCodes.InvalidPushToken, await ApiClient.CodeOfAsync(badToken));
        Assert.Equal(ErrorCodes.InvalidPushToken, await ApiClient.CodeOfAsync(badPlatform));
        Assert.Equal(HttpStatusCode.NoContent, registered.StatusCode);
        Assert.Equal(("Splitbox", $"Nou WOD: «{wod.Title}»"), (toAna[0].Title, toAna[0].Body));
        Assert.DoesNotContain("Ana", toAna[0].Body, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NoContent, takenOver.StatusCode);
        Assert.Equal("Nuevo WOD: «Segundo»", afterTakeover[1].Body);
        Assert.Equal(HttpStatusCode.NoContent, signedOut.StatusCode);
        Assert.Equal(2, server.Pushes.Pushed.Count(push => push.Token == AnasPhone));
    }

    [Fact]
    public async Task ATokenThePushServiceNoLongerKnows_IsForgotten()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        const string OldPhone = "fcm-old";
        (await PushAsync(server, box.Athlete, new PushDeviceRequest(OldPhone, PushPlatforms.Ios, null))).EnsureSuccessStatusCode();
        server.Pushes.GoneTokens[OldPhone] = true;

        await CreateAsync(server, box);
        int left = 1;
        for (int attempt = 0; attempt < 100 && left > 0; attempt++)
        {
            await Task.Delay(50);
            left = await server.WithScopeAsync(services => services.GetRequiredService<ErgApp.Server.Infrastructure.Persistence.ErgAppDbContext>()
                .Set<ErgApp.Server.Domain.Inbox.PushDevice>().CountAsync());
        }

        server.Pushes.GoneTokens.Clear();
        await CreateAsync(server, box, Ladder(s_today.AddDays(1)) with { Title = "Otro" });
        await Task.Delay(300);

        Assert.Equal(0, left);
        Assert.Empty(server.Pushes.Pushed);
    }

    [Fact]
    public async Task TheInbox_TellsAboutANewWod_WhoGotAhead_AndALike_OnceEach()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        string luis = await AthleteAsync(server, box, "luis@box.com");
        WodResponse wod = await CreateAsync(server, box);
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-60);
        UploadResultRequest anas = Result(box.Id, wod.Id, at, 430);
        await Upload(server, box.Athlete, anas);
        await Upload(server, luis, Result(box.Id, wod.Id, at, 400));
        await Upload(server, luis, Result(box.Id, wod.Id, at.AddMinutes(10), 390));
        HttpClient coach = Client(server, box.Coach);
        await coach.PutAsync(new Uri($"/v1/results/{anas.Id}/like", UriKind.Relative), null);
        await coach.DeleteAsync(new Uri($"/v1/results/{anas.Id}/like", UriKind.Relative));
        await coach.PutAsync(new Uri($"/v1/results/{anas.Id}/like", UriKind.Relative), null);

        NoticesPageResponse anasInbox = await NoticesAsync(server, box.Athlete);
        NoticesPageResponse coachsInbox = await NoticesAsync(server, box.Coach);
        NoticesPageResponse luissInbox = await NoticesAsync(server, luis);
        HttpResponseMessage read = await Client(server, box.Athlete).PostAsync(new Uri("/v1/me/notices/read", UriKind.Relative), null);
        NoticesPageResponse afterReading = await NoticesAsync(server, box.Athlete);

        Assert.Equal([NoticeKinds.Liked, NoticeKinds.Beaten, NoticeKinds.WodPublished], anasInbox.Items.Select(notice => notice.Kind));
        Assert.Equal(3, anasInbox.Unread);
        Assert.All(anasInbox.Items, notice => Assert.NotNull(notice.Actor));
        Assert.Equal((wod.Title, (Guid?)wod.Id), (anasInbox.Items[1].Title, anasInbox.Items[1].SubjectId));
        Assert.Equal((Guid?)anas.Id, anasInbox.Items[0].SubjectId);
        Assert.Empty(coachsInbox.Items);
        Assert.Equal([NoticeKinds.WodPublished], luissInbox.Items.Select(notice => notice.Kind));
        Assert.Equal(HttpStatusCode.NoContent, read.StatusCode);
        Assert.Equal(0, afterReading.Unread);
        Assert.All(afterReading.Items, notice => Assert.True(notice.Read));
    }

    [Fact]
    public async Task NobodyIsToldWhoGotAhead_WhileTheRankingIsHidden_OrWhenTheResultIsHidden()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        string luis = await AthleteAsync(server, box, "luis@box.com");
        WodResponse hiddenRanking = await CreateAsync(server, box, Ladder(s_today) with { HideRanking = true });
        WodResponse open = await CreateAsync(server, box, Ladder(s_today) with { Kind = WodKinds.Extra });
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-60);
        await Upload(server, box.Athlete, Result(box.Id, hiddenRanking.Id, at, 430));
        await Upload(server, luis, Result(box.Id, hiddenRanking.Id, at, 400));
        await Upload(server, box.Athlete, Result(box.Id, open.Id, at, 430));
        await Upload(server, luis, Result(box.Id, open.Id, at, 400) with { Hidden = true });

        NoticesPageResponse anasInbox = await NoticesAsync(server, box.Athlete);

        Assert.DoesNotContain(anasInbox.Items, notice => notice.Kind == NoticeKinds.Beaten);
    }

    [Fact]
    public async Task ACoachsDecision_OnAResultTypedInByHand_ReachesItsOwner_AndAForgottenAccountLeavesNoNotices()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        string luis = await AthleteAsync(server, box, "luis@box.com");
        WodResponse wod = await CreateAsync(server, box, TwoK(s_today));
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-60);
        UploadResultRequest typed = TypedTwoK(box.Id, wod.Id, at, 430);
        await Upload(server, box.Athlete, typed);
        await Upload(server, luis, TypedTwoK(box.Id, wod.Id, at, 450) with { Origin = ResultOrigins.Monitor });
        (await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/results/{typed.Id}/review", new ReviewResultRequest(true, null), ContractsJsonContext.Default.ReviewResultRequest)).EnsureSuccessStatusCode();

        NoticesPageResponse anasInbox = await NoticesAsync(server, box.Athlete);
        NoticesPageResponse luissInbox = await NoticesAsync(server, luis);
        (await Client(server, box.Athlete).PostAsJsonAsync("/v1/me/delete", new DeleteAccountRequest(ApiClient.GoodPassword), ContractsJsonContext.Default.DeleteAccountRequest)).EnsureSuccessStatusCode();
        NoticesPageResponse luissInboxAfter = await NoticesAsync(server, luis);

        NoticeResponse reviewed = Assert.Single(anasInbox.Items, notice => notice.Kind == NoticeKinds.ResultReviewed);
        Assert.Equal((true, (Guid?)typed.Id), (reviewed.Approved, reviewed.SubjectId));
        Assert.Contains(luissInbox.Items, notice => notice.Kind == NoticeKinds.Beaten);
        Assert.DoesNotContain(luissInboxAfter.Items, notice => notice.Kind == NoticeKinds.Beaten);
    }

    [Fact]
    public async Task TheResultsOfTheSessionsPhone_ComeSigned_AndAnythingElseIsFlagged()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = await CreateAsync(server, box);
        using ECDsa phone = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using ECDsa other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        HttpClient ana = Client(server, box.Athlete);
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-60);

        HttpResponseMessage notAKey = await ana.PutAsJsonAsync("/v1/me/device-key", new DeviceKeyRequest("bm8="), ContractsJsonContext.Default.DeviceKeyRequest);
        HttpResponseMessage registered = await ana.PutAsJsonAsync("/v1/me/device-key", new DeviceKeyRequest(PublicKeyOf(phone)), ContractsJsonContext.Default.DeviceKeyRequest);
        HttpResponseMessage swapped = await ana.PutAsJsonAsync("/v1/me/device-key", new DeviceKeyRequest(PublicKeyOf(other)), ContractsJsonContext.Default.DeviceKeyRequest);
        ResultResponse signed = await UploadedAsync(server, box.Athlete, Signed(Result(box.Id, wod.Id, at, 430), phone));
        ResultResponse unsigned = await UploadedAsync(server, box.Athlete, Result(box.Id, wod.Id, at.AddMinutes(10), 420));
        UploadResultRequest tampered = Signed(Result(box.Id, wod.Id, at.AddMinutes(20), 410), phone);
        ResultResponse changed = await UploadedAsync(server, box.Athlete, tampered with { Segments = [tampered.Segments[0] with { ElapsedMs = tampered.Segments[0].ElapsedMs - 5_000 }, tampered.Segments[1], tampered.Segments[2]] });
        ResultResponse otherKey = await UploadedAsync(server, box.Athlete, Signed(Result(box.Id, wod.Id, at.AddMinutes(30), 400), other));

        Assert.Equal(ErrorCodes.InvalidDeviceKey, await ApiClient.CodeOfAsync(notAKey));
        Assert.Equal(HttpStatusCode.NoContent, registered.StatusCode);
        Assert.Equal(ErrorCodes.DeviceKeyTaken, await ApiClient.CodeOfAsync(swapped));
        Assert.Equal((true, (IReadOnlyList<string>?)null), (signed.Summary.HasSignature, signed.Summary.Suspicions));
        Assert.Equal([ResultSuspicions.NotSigned], unsigned.Summary.Suspicions!);
        Assert.Equal([ResultSuspicions.BadSignature], changed.Summary.Suspicions!);
        Assert.Equal([ResultSuspicions.BadSignature], otherKey.Summary.Suspicions!);
    }

    [Fact]
    public async Task ATraceThatAddsUp_TravelsSigned_AndATamperedOneIsFlagged()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = await CreateAsync(server, box);
        using ECDsa phone = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        (await Client(server, box.Athlete).PutAsJsonAsync("/v1/me/device-key", new DeviceKeyRequest(PublicKeyOf(phone)), ContractsJsonContext.Default.DeviceKeyRequest)).EnsureSuccessStatusCode();
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-60);
        UploadResultRequest WithTrace(UploadResultRequest result, Func<int, int> metersAt)
        {
            ResultSegmentDto row = result.Segments[1];
            string trace = StrokeTraces.Encode([.. Enumerable.Range(0, row.ElapsedMs / 1000).Select(second => new StrokeTracePoint(second * 10, metersAt(second), row.AverageWatts, row.AverageStrokeRate, 0))]);
            return result with { Segments = [result.Segments[0], row with { Trace = trace }, result.Segments[2]] };
        }

        int seconds = 450 / 3;
        ResultResponse honest = await UploadedAsync(server, box.Athlete, Signed(WithTrace(Result(box.Id, wod.Id, at, 450), second => second * 500 / seconds), phone));
        UploadResultRequest signedThenEdited = Signed(WithTrace(Result(box.Id, wod.Id, at.AddMinutes(10), 450), second => second * 500 / seconds), phone);
        ResultResponse edited = await UploadedAsync(server, box.Athlete, signedThenEdited with { Segments = [signedThenEdited.Segments[0], signedThenEdited.Segments[1] with { Trace = StrokeTraces.Encode([new StrokeTracePoint(0, 0, 100, 20, 0)]) }, signedThenEdited.Segments[2]] });
        ResultResponse madeUp = await UploadedAsync(server, box.Athlete, Signed(WithTrace(Result(box.Id, wod.Id, at.AddMinutes(20), 450), second => second), phone));

        Assert.Equal((true, (IReadOnlyList<string>?)null), (honest.Summary.HasSignature, honest.Summary.Suspicions));
        Assert.Contains(ResultSuspicions.BadSignature, edited.Summary.Suspicions!);
        Assert.Contains(ResultSuspicions.Trace, madeUp.Summary.Suspicions!);
    }

    [Fact]
    public async Task ACoach_SeesTheFlaggedResults_AndCanTakeOneOutOfTheRanking_OrPutItBack()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = await CreateAsync(server, box);
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-60);
        UploadResultRequest fishy = Result(box.Id, wod.Id, at, 400);
        fishy = fishy with { Segments = [.. fishy.Segments.Select(segment => segment with { AverageWatts = 60 })] };
        await Upload(server, box.Athlete, fishy);
        await Upload(server, box.Manager, Result(box.Id, wod.Id, at, 450));
        HttpClient coach = Client(server, box.Coach);

        ResultsPageResponse flagged = (await coach.GetFromJsonAsync($"/v1/boxes/{box.Id}/results?flagged=true", ContractsJsonContext.Default.ResultsPageResponse))!;
        HttpResponseMessage byAthlete = await Client(server, box.Athlete).GetAsync(new Uri($"/v1/boxes/{box.Id}/results?flagged=true", UriKind.Relative));
        HttpResponseMessage out_ = await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/results/{fishy.Id}/verdict", new ResultVerdictRequest(false, "Vatios que no cuadran"), ContractsJsonContext.Default.ResultVerdictRequest);
        WodRankingResponse withoutIt = await RankingAsync(server, box, wod.Id, "");
        ResultsPageResponse flaggedAfter = (await coach.GetFromJsonAsync($"/v1/boxes/{box.Id}/results?flagged=true", ContractsJsonContext.Default.ResultsPageResponse))!;
        NoticesPageResponse anasInbox = await NoticesAsync(server, box.Athlete);
        await coach.PostAsJsonAsync($"/v1/boxes/{box.Id}/results/{fishy.Id}/verdict", new ResultVerdictRequest(true, null), ContractsJsonContext.Default.ResultVerdictRequest);
        WodRankingResponse backIn = await RankingAsync(server, box, wod.Id, "");

        ResultSummaryResponse seen = Assert.Single(flagged.Items);
        Assert.Equal((fishy.Id, true), (seen.Id, seen.Suspicions!.Contains(ResultSuspicions.WattsPace)));
        Assert.Equal(HttpStatusCode.Forbidden, byAthlete.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, out_.StatusCode);
        Assert.Equal(450_000, Assert.Single(withoutIt.Rows).TotalTimeMs);
        Assert.Empty(flaggedAfter.Items);
        Assert.Contains(anasInbox.Items, notice => notice.Kind == NoticeKinds.ResultReviewed && notice.Approved == false);
        Assert.Equal(2, backIn.Rows.Count);
    }

    [Fact]
    public async Task AWodWithoutMachines_TakesRepetitionsMovementsAndLoads_AndTheRankingCountsTheRepetitionsOfTheLastStation()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodRequest amrap = new(s_today, "Snatch + T2B", null, ResultScorings.Amrap, true, 8 * 60_000,
        [
            new WodSegmentDto(null, "Snatch", ResultTargets.Repetitions, 5, Movement: "snatch", LoadKg: 40),
            new WodSegmentDto(null, "Toes to bar", ResultTargets.Repetitions, 10, Movement: "toes_to_bar"),
        ], Kind: WodKinds.Extra);
        HttpResponseMessage repsOnAMachine = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods",
            amrap with { Segments = [new WodSegmentDto(ResultMachines.Row, null, ResultTargets.Repetitions, 10)] }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage oddMovement = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods",
            amrap with { Segments = [amrap.Segments[0] with { Movement = "Snatch!" }] }, ContractsJsonContext.Default.WodRequest);
        WodResponse wod = await CreateAsync(server, box, amrap);
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-30);
        UploadResultRequest done = Hybrid(box.Id, wod.Id, at, rounds: 3, lastReps: 4);
        UploadResultRequest lessDone = Hybrid(box.Id, wod.Id, at, rounds: 3, lastReps: 2);
        HttpResponseMessage good = await Upload(server, box.Athlete, done);
        await Upload(server, box.Coach, lessDone);
        HttpResponseMessage tooMany = await Upload(server, box.Manager, Hybrid(box.Id, wod.Id, at, rounds: 1, lastReps: 3) is var bad
            ? bad with { Segments = [bad.Segments[0] with { Repetitions = 10_000 }, .. bad.Segments.Skip(1)] }
            : bad);

        WodRankingResponse ranking = await RankingAsync(server, box, wod.Id, "");

        Assert.Equal(ErrorCodes.InvalidWod, await ApiClient.CodeOfAsync(repsOnAMachine));
        Assert.Equal(ErrorCodes.InvalidWod, await ApiClient.CodeOfAsync(oddMovement));
        Assert.Equal(("snatch", 40.0, ResultTargets.Repetitions), (wod.Segments[0].Movement, wod.Segments[0].LoadKg!.Value, wod.Segments[0].Target));
        Assert.Equal(HttpStatusCode.Created, good.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Equal([(6, 4), (6, 2)], ranking.Rows.Select(row => (row.CompletedSegments, row.PartialWork)));
    }

    [Fact]
    public async Task AboveTheStrokeRateCap_TheResultStaysTheAthletes_ButOutOfTheWodsRanking()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodRequest capped = Ladder(s_today) with { Segments = [.. Ladder(s_today).Segments.Select(segment => segment.Machine == ResultMachines.Row ? segment with { StrokeRateCap = 28 } : segment)] };
        HttpResponseMessage capBelowTarget = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods",
            capped with { Segments = [.. capped.Segments.Select(segment => segment.Machine == ResultMachines.Row ? segment with { StrokeRateCap = 24 } : segment)] }, ContractsJsonContext.Default.WodRequest);
        HttpResponseMessage capOffTheMachines = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods",
            capped with { Segments = [new WodSegmentDto(null, "Burpees", ResultTargets.Repetitions, 20, StrokeRateCap: 30)] }, ContractsJsonContext.Default.WodRequest);
        WodResponse wod = await CreateAsync(server, box, capped);
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-60);
        UploadResultRequest fast = Result(box.Id, wod.Id, at, 380);
        fast = fast with { Segments = [.. fast.Segments.Select(segment => segment.Machine == ResultMachines.Row ? segment with { AverageStrokeRate = 34 } : segment)] };

        ResultResponse over = await UploadedAsync(server, box.Athlete, fast);
        await UploadedAsync(server, box.Coach, Result(box.Id, wod.Id, at, 420));
        WodRankingResponse ranking = await RankingAsync(server, box, wod.Id, "");

        Assert.Equal(ErrorCodes.InvalidWod, await ApiClient.CodeOfAsync(capBelowTarget));
        Assert.Equal(ErrorCodes.InvalidWod, await ApiClient.CodeOfAsync(capOffTheMachines));
        Assert.Equal(28, wod.Segments.Single(segment => segment.Machine == ResultMachines.Row).StrokeRateCap);
        Assert.True(over.Summary.BrokeRateCap);
        Assert.Equal(420_000, Assert.Single(ranking.Rows).TotalTimeMs);
    }

    [Fact]
    public async Task ACoach_ArchivesAWrongResult_OutOfTheRankingWithItsAthleteTold_AndCanPutItBack_NeverTheirOwn()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = await CreateAsync(server, box);
        DateTimeOffset at = DateTimeOffset.UtcNow.AddMinutes(-60);
        UploadResultRequest anas = Result(box.Id, wod.Id, at, 400);
        UploadResultRequest coachs = Result(box.Id, wod.Id, at, 450);
        await Upload(server, box.Athlete, anas);
        await Upload(server, box.Coach, coachs);
        HttpClient coach = Client(server, box.Coach);

        HttpResponseMessage byAthlete = await Client(server, box.Athlete).PutAsJsonAsync($"/v1/boxes/{box.Id}/results/{coachs.Id}/archived", new ArchiveResultRequest(true), ContractsJsonContext.Default.ArchiveResultRequest);
        HttpResponseMessage ownResult = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/results/{coachs.Id}/archived", new ArchiveResultRequest(true), ContractsJsonContext.Default.ArchiveResultRequest);
        HttpResponseMessage archived = await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/results/{anas.Id}/archived", new ArchiveResultRequest(true), ContractsJsonContext.Default.ArchiveResultRequest);
        WodRankingResponse without = await RankingAsync(server, box, wod.Id, "");
        ResultsPageResponse anasResults = (await Client(server, box.Athlete).GetFromJsonAsync("/v1/me/results", ContractsJsonContext.Default.ResultsPageResponse))!;
        NoticesPageResponse anasInbox = await NoticesAsync(server, box.Athlete);
        await coach.PutAsJsonAsync($"/v1/boxes/{box.Id}/results/{anas.Id}/archived", new ArchiveResultRequest(false), ContractsJsonContext.Default.ArchiveResultRequest);
        WodRankingResponse back = await RankingAsync(server, box, wod.Id, "");

        Assert.Equal(HttpStatusCode.Forbidden, byAthlete.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, ownResult.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, archived.StatusCode);
        Assert.Equal(450_000, Assert.Single(without.Rows).TotalTimeMs);
        Assert.True(Assert.Single(anasResults.Items).Archived);
        Assert.Contains(anasInbox.Items, notice => notice.Kind == NoticeKinds.ResultArchived && notice.SubjectId == anas.Id);
        Assert.Equal(2, back.Rows.Count);
    }

    [Fact]
    public async Task ACoach_GivesAResultToTheMemberWhoDidIt_BothAreTold_AndNeverToSomeoneOutsideTheBox()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        CreatedMemberResponse luis = await server.AddMemberAsync(box.Id, box.Manager, "luis@box.com");
        string luisToken = (await server.FirstSignInAsync("luis@box.com", luis.TemporaryPassword!)).AccessToken;
        (_, TokensResponse otherBox) = await server.BoxWithAdminAsync("Otro box", "otro@box.com");
        Guid outsider = (await Client(server, otherBox.AccessToken).GetFromJsonAsync("/v1/me", ContractsJsonContext.Default.AccountResponse))!.Id;
        WodResponse wod = await CreateAsync(server, box);
        UploadResultRequest onAnasPhone = Result(box.Id, wod.Id, DateTimeOffset.UtcNow.AddMinutes(-60), 400);
        await Upload(server, box.Athlete, onAnasPhone);
        HttpClient coach = Client(server, box.Coach);
        string to = $"/v1/boxes/{box.Id}/results/{onAnasPhone.Id}/athlete";

        HttpResponseMessage byAthlete = await Client(server, box.Athlete).PutAsJsonAsync(to, new TransferResultRequest(luis.UserId), ContractsJsonContext.Default.TransferResultRequest);
        HttpResponseMessage outside = await coach.PutAsJsonAsync(to, new TransferResultRequest(outsider), ContractsJsonContext.Default.TransferResultRequest);
        HttpResponseMessage given = await coach.PutAsJsonAsync(to, new TransferResultRequest(luis.UserId), ContractsJsonContext.Default.TransferResultRequest);
        ResultsPageResponse anas = (await Client(server, box.Athlete).GetFromJsonAsync("/v1/me/results", ContractsJsonContext.Default.ResultsPageResponse))!;
        ResultsPageResponse luiss = (await Client(server, luisToken).GetFromJsonAsync("/v1/me/results", ContractsJsonContext.Default.ResultsPageResponse))!;
        WodRankingResponse ranking = await RankingAsync(server, box, wod.Id, "");

        Assert.Equal(HttpStatusCode.Forbidden, byAthlete.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, outside.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, given.StatusCode);
        Assert.Empty(anas.Items);
        Assert.Equal(onAnasPhone.Id, Assert.Single(luiss.Items).Id);
        Assert.Equal(luis.UserId, Assert.Single(ranking.Rows).UserId);
        Assert.Contains((await NoticesAsync(server, luisToken)).Items, notice => notice.Kind == NoticeKinds.ResultReceived);
        Assert.Contains((await NoticesAsync(server, box.Athlete)).Items, notice => notice.Kind == NoticeKinds.ResultGivenAway);
    }

    [Fact]
    public async Task TheManager_SetsWhetherNewRankingsStartHidden_AndNobodyElseCan()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        string path = $"/v1/boxes/{box.Id}/ranking-default";

        HttpResponseMessage byCoach = await Client(server, box.Coach).PutAsJsonAsync(path, new RankingDefaultRequest(true), ContractsJsonContext.Default.RankingDefaultRequest);
        HttpResponseMessage byManager = await Client(server, box.Manager).PutAsJsonAsync(path, new RankingDefaultRequest(true), ContractsJsonContext.Default.RankingDefaultRequest);
        BoxResponse seen = (await Client(server, box.Athlete).GetFromJsonAsync($"/v1/boxes/{box.Id}", ContractsJsonContext.Default.BoxResponse))!;

        Assert.Equal(HttpStatusCode.Forbidden, byCoach.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, byManager.StatusCode);
        Assert.True(seen.HidesRankingsByDefault);
    }

    /// <summary>An AMRAP of 5 snatches and 10 toes-to-bar: so many rounds, then some snatches when the time ran out.</summary>
    private static UploadResultRequest Hybrid(Guid boxId, Guid wodId, DateTimeOffset at, int rounds, int lastReps)
    {
        List<ResultSegmentDto> segments = [];
        DateTimeOffset start = at;
        for (int round = 0; round < rounds; round++)
        {
            segments.Add(new ResultSegmentDto(null, "Snatch", ResultTargets.Repetitions, 5, start, 60_000, 0, 0, 0, 0, Movement: "snatch", LoadKg: 40, Repetitions: 5));
            segments.Add(new ResultSegmentDto(null, "Toes to bar", ResultTargets.Repetitions, 10, start.AddMinutes(1), 60_000, 0, 0, 0, 0, Movement: "toes_to_bar", Repetitions: 10));
            start = start.AddMinutes(2);
        }

        segments.Add(new ResultSegmentDto(null, "Snatch", ResultTargets.Repetitions, 5, start, 8 * 60_000 - (rounds * 120_000), 0, 0, 0, 0, IsPartial: true, Movement: "snatch", LoadKg: 40, Repetitions: lastReps));
        return new UploadResultRequest(Guid.NewGuid(), boxId, "Snatch + T2B", ResultOrigins.Monitor, ResultScorings.Amrap, true, 2, false, at, segments, wodId);
    }

    private static UploadResultRequest Result(Guid boxId, Guid wodId, DateTimeOffset at, int seconds)
    {
        int third = seconds * 1000 / 3;
        return new UploadResultRequest(Guid.NewGuid(), boxId, "Escalera 3 máquinas", ResultOrigins.Monitor, ResultScorings.ForTime, true, 3, false, at,
        [
            new ResultSegmentDto(ResultMachines.Ski, null, ResultTargets.Meters, 500, at, third, 500, 30, 40, 200),
            new ResultSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 500, at.AddMilliseconds(third), third, 500, 30, 26, 220),
            new ResultSegmentDto(ResultMachines.Bike, null, ResultTargets.Meters, 1000, at.AddMilliseconds(2 * third), seconds * 1000 - (2 * third), 1000, 25, 85, 210),
        ], wodId);
    }

    /// <summary>A 2000 m copied from the monitor by hand, for the <see cref="TwoK"/> WOD.</summary>
    private static UploadResultRequest TypedTwoK(Guid boxId, Guid wodId, DateTimeOffset at, int seconds)
        => new(Guid.NewGuid(), boxId, "2000 m", ResultOrigins.Manual, ResultScorings.ForTime, true, 1, false, at,
            [new ResultSegmentDto(ResultMachines.Row, null, ResultTargets.Meters, 2000, at, seconds * 1000, 2000, 100, 28, 230)], wodId);

    private static async Task<WodResponse> CreateAsync(ServerFactory server, Box box, WodRequest? request = null)
    {
        HttpResponseMessage created = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", request ?? Ladder(s_today), ContractsJsonContext.Default.WodRequest);
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync(ContractsJsonContext.Default.WodResponse))!;
    }

    private static async Task<WodRankingResponse> RankingAsync(ServerFactory server, Box box, Guid wodId, string query)
        => (await Client(server, box.Athlete).GetFromJsonAsync($"/v1/boxes/{box.Id}/wods/{wodId}/ranking{query}", ContractsJsonContext.Default.WodRankingResponse))!;

    private static async Task Profile(ServerFactory server, string token, AthleteProfileDto profile)
        => (await Client(server, token).PutAsJsonAsync("/v1/me/profile", profile, ContractsJsonContext.Default.AthleteProfileDto)).EnsureSuccessStatusCode();

    private static HttpClient Client(ServerFactory server, string token) => server.CreateClient().WithToken(token);

    private static Task<HttpResponseMessage> PushAsync(ServerFactory server, string token, PushDeviceRequest request)
        => Client(server, token).PutAsJsonAsync("/v1/me/push", request, ContractsJsonContext.Default.PushDeviceRequest);

    private static string PublicKeyOf(ECDsa key) => Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());

    private static UploadResultRequest Signed(UploadResultRequest result, ECDsa key)
        => result with { Signature = Convert.ToBase64String(key.SignData(ResultSignatures.ContentOf(result), HashAlgorithmName.SHA256)) };

    private static async Task<ResultResponse> UploadedAsync(ServerFactory server, string token, UploadResultRequest result)
    {
        HttpResponseMessage response = await Upload(server, token, result);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync(ContractsJsonContext.Default.ResultResponse))!;
    }

    private static async Task<NoticesPageResponse> NoticesAsync(ServerFactory server, string token)
        => (await Client(server, token).GetFromJsonAsync("/v1/me/notices", ContractsJsonContext.Default.NoticesPageResponse))!;

    /// <summary>Another athlete of the box, without any permission, past their temporary password.</summary>
    private static async Task<string> AthleteAsync(ServerFactory server, Box box, string email)
    {
        CreatedMemberResponse member = await server.AddMemberAsync(box.Id, box.Manager, email);
        return (await server.FirstSignInAsync(email, member.TemporaryPassword!)).AccessToken;
    }

    private static Task<HttpResponseMessage> Upload(ServerFactory server, string token, UploadResultRequest result)
        => Client(server, token).PostAsJsonAsync("/v1/results", result, ContractsJsonContext.Default.UploadResultRequest);

    /// <summary>A box with its manager, a coach and an athlete, all called Ana and past their temporary passwords.</summary>
    private sealed record Box(Guid Id, string Manager, string Coach, string Athlete)
    {
        public static async Task<Box> CreateAsync(ServerFactory server)
        {
            (Guid boxId, TokensResponse manager) = await server.BoxWithAdminAsync("Box Splitbox", "admin@box.com");
            (await server.CreateClient().WithToken(manager.AccessToken).PutAsJsonAsync($"/v1/boxes/{boxId}/time-zone", new ChangeTimeZoneRequest(DaytimeZone.Id), ContractsJsonContext.Default.ChangeTimeZoneRequest)).EnsureSuccessStatusCode();
            CreatedMemberResponse coach = await server.AddMemberAsync(boxId, manager.AccessToken, "coach@box.com", isCoach: true);
            CreatedMemberResponse athlete = await server.AddMemberAsync(boxId, manager.AccessToken, "ana@box.com");
            return new Box(
                boxId,
                manager.AccessToken,
                (await server.FirstSignInAsync("coach@box.com", coach.TemporaryPassword!)).AccessToken,
                (await server.FirstSignInAsync("ana@box.com", athlete.TemporaryPassword!)).AccessToken);
        }
    }
}

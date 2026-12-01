using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Athletes;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;

namespace ErgApp.Server.Tests.Api;

public sealed class WodApiTests
{
    /// <summary>Today in the box (Europe/Madrid, the default).</summary>
    private static readonly DateOnly s_today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid")).DateTime);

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
        await Upload(server, box.Manager, Result(box.Id, wod.Id, at.AddMinutes(30), 400) with { Origin = ResultOrigins.Manual });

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
    public async Task AManualResult_EntersTheRanking_OnceACoachApprovesIt()
    {
        using ServerFactory server = new();
        Box box = await Box.CreateAsync(server);
        WodResponse wod = await CreateAsync(server, box);
        UploadResultRequest manual = Result(box.Id, wod.Id, DateTimeOffset.UtcNow.AddMinutes(-30), 400) with { Origin = ResultOrigins.Manual };
        await Upload(server, box.Athlete, manual);

        WodRankingResponse before = await RankingAsync(server, box, wod.Id, "");
        await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/results/{manual.Id}/review", new ReviewResultRequest(true, null), ContractsJsonContext.Default.ReviewResultRequest);
        WodRankingResponse after = await RankingAsync(server, box, wod.Id, "?origin=manual");

        Assert.Empty(before.Rows);
        Assert.Equal(ResultOrigins.Manual, Assert.Single(after.Rows).Origin);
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

    private static async Task<WodResponse> CreateAsync(ServerFactory server, Box box)
    {
        HttpResponseMessage created = await Client(server, box.Coach).PostAsJsonAsync($"/v1/boxes/{box.Id}/wods", Ladder(s_today), ContractsJsonContext.Default.WodRequest);
        created.EnsureSuccessStatusCode();
        return (await created.Content.ReadFromJsonAsync(ContractsJsonContext.Default.WodResponse))!;
    }

    private static async Task<WodRankingResponse> RankingAsync(ServerFactory server, Box box, Guid wodId, string query)
        => (await Client(server, box.Athlete).GetFromJsonAsync($"/v1/boxes/{box.Id}/wods/{wodId}/ranking{query}", ContractsJsonContext.Default.WodRankingResponse))!;

    private static async Task Profile(ServerFactory server, string token, AthleteProfileDto profile)
        => (await Client(server, token).PutAsJsonAsync("/v1/me/profile", profile, ContractsJsonContext.Default.AthleteProfileDto)).EnsureSuccessStatusCode();

    private static HttpClient Client(ServerFactory server, string token) => server.CreateClient().WithToken(token);

    private static Task<HttpResponseMessage> Upload(ServerFactory server, string token, UploadResultRequest result)
        => Client(server, token).PostAsJsonAsync("/v1/results", result, ContractsJsonContext.Default.UploadResultRequest);

    /// <summary>A box with its manager, a coach and an athlete, all called Ana and past their temporary passwords.</summary>
    private sealed record Box(Guid Id, string Manager, string Coach, string Athlete)
    {
        public static async Task<Box> CreateAsync(ServerFactory server)
        {
            (Guid boxId, TokensResponse manager) = await server.BoxWithAdminAsync("Box Thre3ways", "admin@box.com");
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

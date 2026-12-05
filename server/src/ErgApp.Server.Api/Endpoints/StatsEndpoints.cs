using ErgApp.Contracts.V1.Stats;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Stats;

using Http = Microsoft.AspNetCore.Http.Results;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>The box's numbers, for its coaches.</summary>
internal static class StatsEndpoints
{
    public static IEndpointRouteBuilder MapStatsEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/v1/boxes/{boxId:guid}/stats", async (Guid boxId, HttpContext context, BoxStats stats, CancellationToken cancellationToken) =>
        {
            Outcome<BoxStatsView> outcome = await stats.ExecuteAsync(context.Caller(), boxId, cancellationToken);
            if (!outcome.Succeeded)
            {
                return Problems.For(outcome.Error!.Value);
            }

            BoxStatsView view = outcome.Value!;
            return Http.Ok(new BoxStatsResponse(
                [.. view.Weeks.Select(week => new BoxWeekResponse(week.Monday, week.Workouts, week.Athletes, week.Meters))],
                view.Members,
                view.ActiveLast30Days,
                [.. view.TopThisMonth.Select(athlete => new BoxAthleteTotalResponse(athlete.UserId, athlete.DisplayName, athlete.Meters, athlete.Workouts))],
                [.. view.Wods.Select(wod => new BoxWodTurnoutResponse(wod.WodId, wod.Title, wod.Day, wod.Athletes))]));
        }).WithTags("Boxes");

        return endpoints;
    }
}

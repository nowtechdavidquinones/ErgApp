using ErgApp.Contracts.V1.Challenges;
using ErgApp.Contracts.V1.Results;
using ErgApp.Server.Api.Security;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Challenges;
using ErgApp.Server.Application.Rankings;
using ErgApp.Server.Domain.Challenges;
using ErgApp.Server.Domain.Results;

using Http = Microsoft.AspNetCore.Http.Results;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>A box's accumulated challenges and their standings. Members see them; coaches set them up.</summary>
internal static class ChallengeEndpoints
{
    public static IEndpointRouteBuilder MapChallengeEndpoints(this IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder challenges = endpoints.MapGroup("/v1/boxes/{boxId:guid}/challenges").WithTags("Challenges");

        challenges.MapGet("/", async (Guid boxId, HttpContext context, BoxChallenges boxChallenges, CancellationToken cancellationToken) =>
        {
            Outcome<IReadOnlyList<Challenge>> outcome = await boxChallenges.ListAsync(context.Caller(), boxId, cancellationToken);
            return outcome.Succeeded
                ? Http.Ok<IReadOnlyList<ChallengeResponse>>([.. outcome.Value!.Select(challenge => ToResponse(challenge))])
                : Problems.For(outcome.Error!.Value);
        });

        challenges.MapGet("/{challengeId:guid}", async (Guid boxId, Guid challengeId, HttpContext context, BoxChallenges boxChallenges, CancellationToken cancellationToken) =>
            Answer(await boxChallenges.GetAsync(context.Caller(), boxId, challengeId, cancellationToken)));

        challenges.MapPost("/", async (Guid boxId, ChallengeRequest request, HttpContext context, BoxChallenges boxChallenges, CancellationToken cancellationToken) =>
        {
            Outcome<Challenge> outcome = await boxChallenges.CreateAsync(context.Caller(), boxId, ToInput(request), cancellationToken);
            return outcome.Succeeded
                ? Http.Created($"/v1/boxes/{boxId}/challenges/{outcome.Value!.Id}", ToResponse(outcome.Value))
                : Problems.For(outcome.Error!.Value, outcome.Details);
        });

        challenges.MapPut("/{challengeId:guid}", async (Guid boxId, Guid challengeId, ChallengeRequest request, HttpContext context, BoxChallenges boxChallenges, CancellationToken cancellationToken) =>
            Answer(await boxChallenges.ChangeAsync(context.Caller(), boxId, challengeId, ToInput(request), cancellationToken)));

        challenges.MapDelete("/{challengeId:guid}", async (Guid boxId, Guid challengeId, HttpContext context, BoxChallenges boxChallenges, CancellationToken cancellationToken) =>
            AccountEndpoints.Done(await boxChallenges.DeleteAsync(context.Caller(), boxId, challengeId, cancellationToken)));

        challenges.MapGet("/{challengeId:guid}/ranking", async (Guid boxId, Guid challengeId, string? sex, string? age, string? weight, HttpContext context, ChallengeRanking ranking, CancellationToken cancellationToken) =>
        {
            RankingFilter filter = new(AthleteMapping.ToSex(sex), AthleteMapping.ToAgeBand(age), AthleteMapping.ToWeightClass(weight));
            Outcome<ChallengeStanding> outcome = await ranking.ExecuteAsync(context.Caller(), boxId, challengeId, filter, cancellationToken);
            if (!outcome.Succeeded)
            {
                return Problems.For(outcome.Error!.Value);
            }

            return Http.Ok(ToRanking(outcome.Value!, context.Caller().UserId));
        });

        return endpoints;
    }

    internal static ChallengeRankingResponse ToRanking(ChallengeStanding standing, Guid caller)
    {
        ArgumentNullException.ThrowIfNull(standing);
        return new ChallengeRankingResponse(
                ToResponse(standing.Challenge, caller),
                [.. standing.Rows.Select(row => new ChallengeRankingRowResponse(
                    row.Position,
                    row.Athlete.UserId,
                    row.Athlete.DisplayName,
                    AthleteMapping.From(row.Athlete.Sex),
                    row.Athlete.AgeBand,
                    AthleteMapping.From(row.Athlete.WeightClass),
                    row.Progress.Total,
                    row.Progress.Workouts))],
                new ChallengeMineResponse(
                    standing.Mine.Position,
                    standing.Mine.Progress.Total,
                    [.. standing.Mine.Progress.ByMachine.OrderBy(entry => entry.Key).Select(entry => new MachineTotalResponse(ResultMapping.From(entry.Key)!, entry.Value))],
                    standing.Mine.Progress.Workouts),
                standing.DaysLeft,
                standing.Hidden,
                standing.AgeBands.Codes);
    }

    private static IResult Answer(Outcome<Challenge> outcome)
        => outcome.Succeeded ? Http.Ok(ToResponse(outcome.Value!)) : Problems.For(outcome.Error!.Value, outcome.Details);

    internal static ChallengeInput ToInput(ChallengeRequest request) => new(
        request.Name,
        request.Description,
        request.FirstDay,
        request.LastDay,
        request.Metric switch
        {
            ChallengeMetrics.Meters => ChallengeMetric.Meters,
            ChallengeMetrics.Calories => ChallengeMetric.Calories,
            ChallengeMetrics.Time => ChallengeMetric.Time,
            _ => (ChallengeMetric)(-1),
        },
        (request.Machines ?? []).Aggregate(ChallengeMachines.None, (machines, machine) => machines | machine switch
        {
            ResultMachines.Row => ChallengeMachines.Row,
            ResultMachines.Ski => ChallengeMachines.Ski,
            ResultMachines.Bike => ChallengeMachines.Bike,
            _ => (ChallengeMachines)8,
        }),
        request.Goal,
        request.HideRanking);

    internal static ChallengeResponse ToResponse(Challenge challenge, Guid? caller = null) => new(
        challenge.Id,
        challenge.BoxId ?? Guid.Empty,
        challenge.Name,
        challenge.Description,
        challenge.FirstDay,
        challenge.LastDay,
        challenge.Metric switch
        {
            ChallengeMetric.Calories => ChallengeMetrics.Calories,
            ChallengeMetric.Time => ChallengeMetrics.Time,
            _ => ChallengeMetrics.Meters,
        },
        [.. Enum.GetValues<ErgMachine>().Where(challenge.Counts).Select(machine => ResultMapping.From(machine)!)],
        challenge.Goal,
        challenge.HidesRankingUntilEnd,
        challenge.IsGlobal,
        caller is Guid member && challenge.HasMember(member),
        challenge.Members.Count);
}

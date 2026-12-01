using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Rankings;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Wods;

/// <summary>
/// The WOD's ranking for the box's members: for each current member, the result for it that counts in the box (read
/// from the monitor, or typed in by hand and approved by a coach) — their best, or their first when the WOD allows only
/// one attempt — best first, with the filters of the Concept2 rankings.
/// </summary>
public sealed class WodRanking(IWodStore wods, IResultStore resultStore, BoxAccess access, BoxAthletes athletes)
{
    public async Task<Outcome<WodStanding>> ExecuteAsync(Caller caller, Guid boxId, Guid wodId, RankingFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(filter);
        Outcome<BoxCaller> member = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<WodStanding>(member.Error!.Value);
        }

        if (!filter.IsValid)
        {
            return Outcome.Fail<WodStanding>(AccountError.InvalidFilter);
        }

        Wod? wod = await wods.FindAsync(wodId, cancellationToken);
        if (wod?.BoxId != boxId)
        {
            return Outcome.Fail<WodStanding>(AccountError.NotFound);
        }

        IReadOnlyDictionary<Guid, Athlete> people = await athletes.OfBoxAsync(boxId, wod.Day.Year, cancellationToken);
        List<(Athlete Athlete, WorkoutResult Best)> best = [.. (await wods.ResultsOfAsync(wodId, cancellationToken))
            .Where(result => result.BoxId == boxId && result.CountsInBox && people.ContainsKey(result.UserId))
            .GroupBy(result => result.UserId)
            .Select(results => (people[results.Key], Counting(wod, results)))
            .Where(row => filter.Fits(row.Item1, row.Item2.Origin))
            .OrderBy(row => row.Item2, ResultScore.BestFirst)
            .ThenBy(row => row.Item1.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
        IReadOnlyList<int> positions = Positions.Of(best, (left, right) => ResultScore.Ties(left.Best, right.Best));
        List<WodRankingRow> rows = [.. best.Select((row, index) => new WodRankingRow(positions[index], row.Athlete, row.Best))];
        IReadOnlyDictionary<Guid, LikeSummary> likes = await resultStore.LikesOfAsync([.. rows.Select(row => row.Result.Id)], caller.UserId, cancellationToken);
        return Outcome.Success(new WodStanding(wod, rows, rows.FirstOrDefault(row => row.Athlete.UserId == caller.UserId), likes));
    }

    /// <summary>The athlete's result that the WOD's rule for attempts counts.</summary>
    private static WorkoutResult Counting(Wod wod, IEnumerable<WorkoutResult> results) => wod.Attempts == WodAttempts.First
        ? results.OrderBy(result => result.StartedAt).First()
        : results.OrderBy(result => result, ResultScore.BestFirst).ThenBy(result => result.StartedAt).First();
}

public sealed record WodRankingRow(int Position, Athlete Athlete, WorkoutResult Result);

/// <summary>The ranking, the caller's own row when they are in it, and the likes of the results in it.</summary>
public sealed record WodStanding(Wod Wod, IReadOnlyList<WodRankingRow> Rows, WodRankingRow? Mine, IReadOnlyDictionary<Guid, LikeSummary> Likes)
{
    public LikeSummary LikesOf(Guid resultId) => Likes.GetValueOrDefault(resultId) ?? LikeSummary.None;
}

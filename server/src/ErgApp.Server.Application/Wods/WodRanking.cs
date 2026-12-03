using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Rankings;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Wods;

/// <summary>
/// The WOD's ranking for the box's members: for each current member, the result for it that counts in the box (read
/// from the monitor, or typed in by hand and approved by a coach) — their best, or their first when the WOD allows only
/// one attempt — Rx before scaled and best first, with the filters of the Concept2 rankings. A result its owner hid
/// stays out (when only the first attempt counts and it is hidden, its owner is out, so hiding never buys a second
/// try); so does one done above a stroke rate cap. While the WOD hides its ranking until it closes, an athlete sees only their own row, without a position;
/// its coaches see everything.
/// </summary>
public sealed class WodRanking(IWodStore wods, IResultStore resultStore, BoxAccess access, BoxAthletes athletes, TimeProvider timeProvider)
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

        Box box = member.Value!.Box;
        List<WodRankingRow> rows = await RankedAsync(box, wod, filter, cancellationToken);
        WodRankingRow? mine = rows.FirstOrDefault(row => row.Athlete.UserId == caller.UserId);
        bool hidden = wod.RankingHiddenAt(timeProvider.GetUtcNow()) && !member.Value!.Membership.Has(BoxPermissions.Coach);
        if (hidden)
        {
            mine = mine is null ? null : mine with { Position = 0 };
            rows = mine is null ? [] : [mine];
        }

        IReadOnlyDictionary<Guid, LikeSummary> likes = await resultStore.LikesOfAsync([.. rows.Select(row => row.Result.Id)], caller.UserId, cancellationToken);
        return Outcome.Success(new WodStanding(wod, rows, mine, likes, hidden, box.AgeBands));
    }

    /// <summary>
    /// The whole ranking for the box's screen, for nobody in particular: whether the WOD hides it until it closes is
    /// for the caller to respect.
    /// </summary>
    public async Task<IReadOnlyList<WodRankingRow>> BoardAsync(Box box, Wod wod, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(box);
        ArgumentNullException.ThrowIfNull(wod);
        return wod.BoxId == box.Id ? await RankedAsync(box, wod, RankingFilter.Everyone, cancellationToken) : [];
    }

    private async Task<List<WodRankingRow>> RankedAsync(Box box, Wod wod, RankingFilter filter, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<Guid, Athlete> people = await athletes.OfBoxAsync(box, wod.Day.Year, cancellationToken);
        List<(Athlete Athlete, WorkoutResult Best)> best = [.. (await wods.ResultsOfAsync(wod.Id, cancellationToken))
            .Where(result => result.BoxId == box.Id && result.CountsInBox && people.ContainsKey(result.UserId))
            .GroupBy(result => result.UserId)
            .Select(results => (Athlete: people[results.Key], Best: Counting(wod, results, filter)))
            .Where(row => row.Best is { IsHidden: false, BrokeRateCap: false } counted && filter.FitsDivision(counted.IsScaled) && filter.Fits(row.Athlete, counted.Origin))
            .Select(row => (row.Athlete, row.Best!))
            .OrderBy(row => row.Item2.IsScaled)
            .ThenBy(row => row.Item2, ResultScore.BestFirst)
            .ThenBy(row => row.Athlete.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
        IReadOnlyList<int> positions = Positions.Of(best, (left, right) => left.Best.IsScaled == right.Best.IsScaled && ResultScore.Ties(left.Best, right.Best));
        return [.. best.Select((row, index) => new WodRankingRow(positions[index], row.Athlete, row.Best))];
    }

    /// <summary>The athlete's result that counts in the whole ranking, if any (it may be hidden).</summary>
    internal static WorkoutResult? CountingOf(Wod wod, IEnumerable<WorkoutResult> results)
    {
        List<WorkoutResult> list = [.. results];
        return list.Count == 0 ? null : Counting(wod, list, RankingFilter.Everyone);
    }

    /// <summary>Whether one result goes before another in the ranking: Rx before scaled, then the better score (a tie is not ahead).</summary>
    internal static bool IsAhead(WorkoutResult result, WorkoutResult other)
        => result.IsScaled != other.IsScaled ? !result.IsScaled : ResultScore.BestFirst.Compare(result, other) < 0;

    /// <summary>
    /// The athlete's result that the WOD's rule for attempts counts: the first one, hidden or not, or the best one
    /// shown in the division asked for, Rx before scaled.
    /// </summary>
    private static WorkoutResult? Counting(Wod wod, IEnumerable<WorkoutResult> results, RankingFilter filter) => wod.Attempts == WodAttempts.First
        ? results.OrderBy(result => result.StartedAt).First()
        : results.Where(result => !result.IsHidden && !result.BrokeRateCap && filter.FitsDivision(result.IsScaled))
            .OrderBy(result => result.IsScaled).ThenBy(result => result, ResultScore.BestFirst).ThenBy(result => result.StartedAt)
            .FirstOrDefault();
}

/// <summary>A row of the ranking; its position is 0 while the ranking is hidden from the caller.</summary>
public sealed record WodRankingRow(int Position, Athlete Athlete, WorkoutResult Result);

/// <summary>
/// The ranking, the caller's own row when they are in it, and the likes of the results in it. While
/// <see cref="Hidden"/> the rows are only the caller's own.
/// </summary>
/// <param name="AgeBands">The box's age groups, for the ranking's filter.</param>
public sealed record WodStanding(Wod Wod, IReadOnlyList<WodRankingRow> Rows, WodRankingRow? Mine, IReadOnlyDictionary<Guid, LikeSummary> Likes, bool Hidden, AgeBands AgeBands)
{
    public LikeSummary LikesOf(Guid resultId) => Likes.GetValueOrDefault(resultId) ?? LikeSummary.None;
}

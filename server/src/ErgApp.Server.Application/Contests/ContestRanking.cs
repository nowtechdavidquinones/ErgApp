using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Rankings;
using ErgApp.Server.Domain.Contests;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Contests;

/// <summary>
/// A contest's ranking for those in it: for each of them, the result that counts (their best, or their first when
/// the contest allows one attempt), best first. Only results read from the monitor count: nobody approves a typed-in
/// one between friends.
/// </summary>
public sealed class ContestRanking(IContestStore contests, IResultStore resultStore, FriendContests friendContests)
{
    public async Task<Outcome<ContestStanding>> ExecuteAsync(Caller caller, Guid contestId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Outcome<Contest> member = await friendContests.MemberOfAsync(caller, contestId, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<ContestStanding>(member.Error!.Value);
        }

        Contest contest = member.Value!;
        HashSet<Guid> people = [.. contest.Members.Select(person => person.UserId)];
        IReadOnlyDictionary<Guid, string> names = await contests.NamesOfAsync(people, cancellationToken);
        List<(Guid UserId, WorkoutResult Result)> best = [.. (await contests.ResultsOfAsync(contestId, cancellationToken))
            .Where(result => result.Origin == ResultOrigin.Monitor && people.Contains(result.UserId))
            .GroupBy(result => result.UserId)
            .Select(results => (results.Key, Counting(contest, results)))
            .OrderBy(row => row.Item2, ResultScore.BestFirst)
            .ThenBy(row => names.GetValueOrDefault(row.Key, string.Empty), StringComparer.CurrentCultureIgnoreCase)];
        IReadOnlyList<int> positions = Positions.Of(best, (left, right) => ResultScore.Ties(left.Result, right.Result));
        List<ContestRankingRow> rows = [.. best.Select((row, index) => new ContestRankingRow(positions[index], row.UserId, names.GetValueOrDefault(row.UserId, string.Empty), row.Result))];
        List<string> waiting = [.. contest.Members
            .Where(person => rows.All(row => row.UserId != person.UserId))
            .Select(person => names.GetValueOrDefault(person.UserId, string.Empty))
            .Order(StringComparer.CurrentCultureIgnoreCase)];
        IReadOnlyDictionary<Guid, LikeSummary> likes = await resultStore.LikesOfAsync([.. rows.Select(row => row.Result.Id)], caller.UserId, cancellationToken);
        return Outcome.Success(new ContestStanding(contest, rows, rows.FirstOrDefault(row => row.UserId == caller.UserId), waiting, likes));
    }

    private static WorkoutResult Counting(Contest contest, IEnumerable<WorkoutResult> results) => contest.Attempts == WodAttempts.First
        ? results.OrderBy(result => result.StartedAt).First()
        : results.OrderBy(result => result, ResultScore.BestFirst).ThenBy(result => result.StartedAt).First();
}

public sealed record ContestRankingRow(int Position, Guid UserId, string DisplayName, WorkoutResult Result);

/// <summary>The ranking, the caller's own row when they are in it, and who has not done it yet.</summary>
public sealed record ContestStanding(Contest Contest, IReadOnlyList<ContestRankingRow> Rows, ContestRankingRow? Mine, IReadOnlyList<string> Waiting, IReadOnlyDictionary<Guid, LikeSummary> Likes)
{
    public LikeSummary LikesOf(Guid resultId) => Likes.GetValueOrDefault(resultId) ?? LikeSummary.None;
}

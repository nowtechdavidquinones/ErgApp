using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Rankings;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Challenges;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Application.Challenges;

/// <summary>
/// The challenge's standings for the box's members: what each current member has added up on the challenge's machines
/// between its days (on the box's clock), the most first, and the caller's own progress machine by machine. Results
/// their owners hid do not add up. While the challenge hides its ranking until it ends, an athlete sees only their
/// own progress; its coaches see everything.
/// </summary>
public sealed class ChallengeRanking(IChallengeStore challenges, IResultStore results, BoxAccess access, BoxAthletes athletes, TimeProvider timeProvider)
{
    public async Task<Outcome<ChallengeStanding>> ExecuteAsync(Caller caller, Guid boxId, Guid challengeId, RankingFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(filter);
        Outcome<BoxCaller> member = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<ChallengeStanding>(member.Error!.Value);
        }

        if (!filter.IsValid || filter.Origin is not null || filter.Scaled is not null)
        {
            return Outcome.Fail<ChallengeStanding>(AccountError.InvalidFilter);
        }

        Challenge? challenge = await challenges.FindAsync(challengeId, cancellationToken);
        if (challenge?.BoxId != boxId)
        {
            return Outcome.Fail<ChallengeStanding>(AccountError.NotFound);
        }

        Box box = member.Value!.Box;
        IReadOnlyDictionary<Guid, Athlete> people = await athletes.OfBoxAsync(box, challenge.FirstDay.Year, cancellationToken);
        IReadOnlyList<WorkoutResult> counted = [.. (await results.OfBoxBetweenAsync(boxId, box.StartOf(challenge.FirstDay), box.StartOf(challenge.LastDay.AddDays(1)), cancellationToken))
            .Where(result => result.CountsInBox && !result.IsHidden && people.ContainsKey(result.UserId))];

        Dictionary<Guid, Progress> progress = counted
            .GroupBy(result => result.UserId)
            .ToDictionary(results => results.Key, results => ProgressOf(challenge, results));
        List<(Athlete Athlete, Progress Progress)> standing = [.. progress
            .Where(entry => entry.Value.Total > 0 && filter.Fits(people[entry.Key], origin: null))
            .Select(entry => (people[entry.Key], entry.Value))
            .OrderByDescending(row => row.Item2.Total)
            .ThenBy(row => row.Item1.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
        IReadOnlyList<int> positions = Positions.Of(standing, (left, right) => left.Progress.Total == right.Progress.Total);
        List<ChallengeRankingRow> rows = [.. standing.Select((row, index) => new ChallengeRankingRow(positions[index], row.Athlete, row.Progress))];

        ChallengeRankingRow? mineInRanking = rows.FirstOrDefault(row => row.Athlete.UserId == caller.UserId);
        Progress mine = progress.TryGetValue(caller.UserId, out Progress? own) ? own : ProgressOf(challenge, []);
        DateOnly today = box.DayAt(timeProvider.GetUtcNow());
        int daysLeft = today > challenge.LastDay ? 0 : challenge.LastDay.DayNumber - Math.Max(today.DayNumber, challenge.FirstDay.DayNumber) + 1;
        bool hidden = challenge.RankingHiddenOn(today) && !member.Value!.Membership.Has(BoxPermissions.Coach);
        if (hidden)
        {
            rows = mineInRanking is null ? [] : [mineInRanking with { Position = 0 }];
            mineInRanking = null;
        }

        return Outcome.Success(new ChallengeStanding(challenge, rows, new ChallengeMine(mineInRanking?.Position, mine), daysLeft, hidden, box.AgeBands));
    }

    internal static Progress ProgressOf(Challenge challenge, IEnumerable<WorkoutResult> results)
    {
        List<WorkoutResult> list = [.. results];
        Dictionary<ErgMachine, long> byMachine = Enum.GetValues<ErgMachine>()
            .Where(challenge.Counts)
            .ToDictionary(machine => machine, machine => list.SelectMany(result => result.Segments)
                .Where(segment => segment.Machine == machine)
                .Sum(challenge.ValueOf));
        int counting = list.Count(result => result.Segments.Any(segment => challenge.ValueOf(segment) > 0));
        return new Progress(byMachine.Values.Sum(), byMachine, counting);
    }
}

/// <summary>What someone has added up: in total, machine by machine, and in how many workouts.</summary>
public sealed record Progress(long Total, IReadOnlyDictionary<ErgMachine, long> ByMachine, int Workouts);

public sealed record ChallengeRankingRow(int Position, Athlete Athlete, Progress Progress);

/// <summary>The caller's progress; no position until they have added something.</summary>
public sealed record ChallengeMine(int? Position, Progress Progress);

/// <summary>The standings; while <see cref="Hidden"/> the rows are only the caller's own, without a position.</summary>
/// <param name="AgeBands">The box's age groups, for the ranking's filter.</param>
public sealed record ChallengeStanding(Challenge Challenge, IReadOnlyList<ChallengeRankingRow> Rows, ChallengeMine Mine, int DaysLeft, bool Hidden, AgeBands AgeBands);

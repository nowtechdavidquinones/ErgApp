using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Stats;

/// <summary>
/// How the box is doing, for its coaches: workouts, athletes and metres week by week (the last 12, in the box's days),
/// who is active, this month's metres per athlete and how many did each of the last four weeks' WODs. Only what the
/// athletes shared with the box counts, and nothing archived or rejected.
/// </summary>
public sealed class BoxStats(IResultStore results, IWodStore wods, IAccountStore accounts, BoxAccess access, TimeProvider timeProvider)
{
    public const int Weeks = 12;

    public async Task<Outcome<BoxStatsView>> ExecuteAsync(Caller caller, Guid boxId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await access.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<BoxStatsView>(coach.Error!.Value);
        }

        Box box = coach.Value!.Box;
        DateTimeOffset now = timeProvider.GetUtcNow();
        DateOnly today = box.DayAt(now);
        DateOnly thisMonday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        DateOnly firstMonday = thisMonday.AddDays(-7 * (Weeks - 1));
        List<WorkoutResult> counted = [.. (await results.OfBoxBetweenAsync(boxId, box.StartOf(firstMonday), now.AddMinutes(1), cancellationToken))
            .Where(result => result.CountsInBox)];

        List<BoxWeek> weeks = [];
        for (DateOnly monday = firstMonday; monday <= thisMonday; monday = monday.AddDays(7))
        {
            DateOnly sunday = monday.AddDays(6);
            List<WorkoutResult> inWeek = [.. counted.Where(result => box.DayAt(result.StartedAt) is DateOnly day && day >= monday && day <= sunday)];
            weeks.Add(new BoxWeek(monday, inWeek.Count, inWeek.Select(result => result.UserId).Distinct().Count(), inWeek.Sum(result => (long)result.TotalMeters)));
        }

        IReadOnlyList<BoxMember> members = [.. (await accounts.MembersOfAsync(boxId, cancellationToken)).Where(member => member.Membership.IsActive)];
        Dictionary<Guid, string> names = members.ToDictionary(member => member.User.Id, member => member.User.DisplayName);
        DateOnly monthAgo = today.AddDays(-29);
        int activeLast30Days = counted.Where(result => box.DayAt(result.StartedAt) >= monthAgo && names.ContainsKey(result.UserId))
            .Select(result => result.UserId).Distinct().Count();

        DateOnly firstOfMonth = new(today.Year, today.Month, 1);
        List<BoxAthleteTotal> topThisMonth = [.. counted
            .Where(result => box.DayAt(result.StartedAt) >= firstOfMonth && names.ContainsKey(result.UserId))
            .GroupBy(result => result.UserId)
            .Select(athlete => new BoxAthleteTotal(athlete.Key, names[athlete.Key], athlete.Sum(result => (long)result.TotalMeters), athlete.Count()))
            .OrderByDescending(athlete => athlete.Meters).ThenBy(athlete => athlete.DisplayName, StringComparer.CurrentCulture)
            .Take(10)];

        IReadOnlyList<Wod> recentWods = await wods.OfBoxAsync(boxId, today.AddDays(-27), today, cancellationToken);
        List<BoxWodTurnout> turnout = [.. recentWods
            .OrderByDescending(wod => wod.Day).ThenBy(wod => wod.Kind)
            .Select(wod => new BoxWodTurnout(wod.Id, wod.Title, wod.Day, counted.Where(result => result.WodId == wod.Id).Select(result => result.UserId).Distinct().Count()))];

        return Outcome.Success(new BoxStatsView(weeks, members.Count, activeLast30Days, topThisMonth, turnout));
    }
}

public sealed record BoxStatsView(IReadOnlyList<BoxWeek> Weeks, int Members, int ActiveLast30Days, IReadOnlyList<BoxAthleteTotal> TopThisMonth, IReadOnlyList<BoxWodTurnout> Wods);

public sealed record BoxWeek(DateOnly Monday, int Workouts, int Athletes, long Meters);

public sealed record BoxAthleteTotal(Guid UserId, string DisplayName, long Meters, int Workouts);

public sealed record BoxWodTurnout(Guid WodId, string Title, DateOnly Day, int Athletes);

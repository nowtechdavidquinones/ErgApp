using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Inbox;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Wods;

/// <summary>
/// A box's WODs: its members see them, its coaches plan, change and remove them. A box has one daily WOD per day at
/// most, and as many extras as it likes. Once somebody has done a WOD it is frozen: neither the workout, its kind, its
/// rule for attempts nor its opening can change, and it can only close later; its title and notes can be corrected.
/// </summary>
public sealed class BoxWods(IWodStore wods, IAccountStore accounts, BoxAccess access, NoticePoster notices, TimeProvider timeProvider)
{
    public const int LongestRangeInDays = 62;

    /// <summary>The WODs between two of the box's days; today's when no day is given.</summary>
    public async Task<Outcome<IReadOnlyList<Wod>>> ListAsync(Caller caller, Guid boxId, DateOnly? from, DateOnly? to, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> member = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<IReadOnlyList<Wod>>(member.Error!.Value);
        }

        DateOnly today = member.Value!.Box.DayAt(timeProvider.GetUtcNow());
        DateOnly first = from ?? to ?? today;
        DateOnly last = to ?? from ?? today;
        if (last < first || last.DayNumber - first.DayNumber > LongestRangeInDays)
        {
            return Outcome.Fail<IReadOnlyList<Wod>>(AccountError.InvalidWod, ["days"]);
        }

        return Outcome.Success<IReadOnlyList<Wod>>(Ordered(await wods.OfBoxAsync(boxId, first, last, cancellationToken)));
    }

    /// <summary>What an athlete can do right now: the WODs open at this moment, the daily one first, then those closing soonest.</summary>
    public async Task<Outcome<IReadOnlyList<Wod>>> ListOpenAsync(Caller caller, Guid boxId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> member = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<IReadOnlyList<Wod>>(member.Error!.Value);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        DateOnly today = member.Value!.Box.DayAt(now);
        int longestInDays = (int)Math.Ceiling(Wod.LongestWindow.TotalDays) + 1;
        IReadOnlyList<Wod> recent = await wods.OfBoxAsync(boxId, today.AddDays(-longestInDays), today.AddDays(1), cancellationToken);
        return Outcome.Success<IReadOnlyList<Wod>>([.. recent.Where(wod => wod.IsOpenAt(now))
            .OrderBy(wod => wod.Kind).ThenBy(wod => wod.ClosesAt).ThenBy(wod => wod.Title, StringComparer.CurrentCulture)]);
    }

    public async Task<Outcome<Wod>> GetAsync(Caller caller, Guid boxId, Guid wodId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> member = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<Wod>(member.Error!.Value);
        }

        Wod? wod = await wods.FindAsync(wodId, cancellationToken);
        return wod?.BoxId == boxId ? Outcome.Success(wod) : Outcome.Fail<Wod>(AccountError.NotFound);
    }

    /// <summary>
    /// A new WOD. Without a window it is open the whole of its day in the box; with one (from <paramref name="opensAt"/>
    /// to <paramref name="closesAt"/>, both or neither) it is listed under the day it opens.
    /// </summary>
    public async Task<Outcome<Wod>> CreateAsync(
        Caller caller,
        Guid boxId,
        DateOnly day,
        WodInput input,
        CancellationToken cancellationToken,
        DateTimeOffset? opensAt = null,
        DateTimeOffset? closesAt = null)
    {
        Outcome<BoxCaller> coach = await access.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<Wod>(coach.Error!.Value);
        }

        (List<string> problems, WodWindow window) = Problems(coach.Value!.Box, day, opensAt, closesAt, input);
        if (problems.Count == 0 && await DailyTakenAsync(boxId, window.Day, input, exceptWodId: null, cancellationToken))
        {
            problems.Add("daily_taken");
        }

        if (problems.Count > 0)
        {
            return Outcome.Fail<Wod>(AccountError.InvalidWod, problems);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        Wod wod = Wod.Plan(boxId, window.Day, window.Opens, window.Closes, input, caller.UserId, now);
        wods.Add(wod);
        accounts.Add(AuditEntry.Record(now, "wod_created", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"wod {wod.Id} for {day:yyyy-MM-dd}"));
        await notices.WodPublishedAsync(wod, caller.UserId, cancellationToken);
        await wods.SaveChangesAsync(cancellationToken);
        return Outcome.Success(wod);
    }

    /// <summary>
    /// Changes a WOD. Once somebody has done it only its title and notes can change, and it can close later.
    /// </summary>
    public async Task<Outcome<Wod>> ChangeAsync(
        Caller caller,
        Guid boxId,
        Guid wodId,
        DateOnly day,
        WodInput input,
        CancellationToken cancellationToken,
        DateTimeOffset? opensAt = null,
        DateTimeOffset? closesAt = null)
    {
        Outcome<(BoxCaller Coach, Wod Wod)> found = await CoachAndWodAsync(caller, boxId, wodId, cancellationToken);
        if (!found.Succeeded)
        {
            return Outcome.Fail<Wod>(found.Error!.Value);
        }

        (BoxCaller coach, Wod wod) = found.Value;
        (List<string> problems, WodWindow window) = Problems(coach.Box, day, opensAt, closesAt, input);
        if (problems.Count == 0 && await DailyTakenAsync(boxId, window.Day, input, wodId, cancellationToken))
        {
            problems.Add("daily_taken");
        }

        if (problems.Count > 0)
        {
            return Outcome.Fail<Wod>(AccountError.InvalidWod, problems);
        }

        IReadOnlyList<WorkoutResult> done = await wods.ResultsOfAsync(wodId, cancellationToken);
        if (done.Count > 0 && (!wod.HasSamePlan(input) || !wod.AllowsWindowOnceDone(window.Opens, window.Closes)))
        {
            return Outcome.Fail<Wod>(AccountError.WodHasResults);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        wod.Change(window.Day, window.Opens, window.Closes, input, now);
        accounts.Add(AuditEntry.Record(now, "wod_changed", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"wod {wodId}"));
        await wods.SaveChangesAsync(cancellationToken);
        return Outcome.Success(wod);
    }

    /// <summary>The results done for it stay with their owners and in the box; they just no longer count for a WOD.</summary>
    public async Task<Outcome<bool>> DeleteAsync(Caller caller, Guid boxId, Guid wodId, CancellationToken cancellationToken)
    {
        Outcome<(BoxCaller Coach, Wod Wod)> found = await CoachAndWodAsync(caller, boxId, wodId, cancellationToken);
        if (!found.Succeeded)
        {
            return Outcome.Fail<bool>(found.Error!.Value);
        }

        await wods.RemoveAsync(found.Value.Wod, cancellationToken);
        accounts.Add(AuditEntry.Record(timeProvider.GetUtcNow(), "wod_deleted", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"wod {wodId}"));
        await wods.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>
    /// Copies a week's WODs (Monday to Sunday) to another week, each to the same weekday and the same hours. A day that
    /// already has a daily WOD keeps it and the copy of that day's daily is left out. Only the copies open by tomorrow
    /// are announced; the rest are seen when their day comes, so a planned month does not ring every phone at once.
    /// </summary>
    public async Task<Outcome<WeekCopy>> CopyWeekAsync(Caller caller, Guid boxId, DateOnly fromMonday, DateOnly toMonday, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await access.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<WeekCopy>(coach.Error!.Value);
        }

        Box box = coach.Value!.Box;
        DateTimeOffset now = timeProvider.GetUtcNow();
        DateOnly today = box.DayAt(now);
        if (fromMonday.DayOfWeek != DayOfWeek.Monday || toMonday.DayOfWeek != DayOfWeek.Monday || fromMonday == toMonday
            || Math.Abs(toMonday.DayNumber - today.DayNumber) > 366)
        {
            return Outcome.Fail<WeekCopy>(AccountError.InvalidWod, ["weeks"]);
        }

        int shift = toMonday.DayNumber - fromMonday.DayNumber;
        IReadOnlyList<Wod> source = await wods.OfBoxAsync(boxId, fromMonday, fromMonday.AddDays(6), cancellationToken);
        HashSet<DateOnly> dailyTaken = [.. (await wods.OfBoxAsync(boxId, toMonday, toMonday.AddDays(6), cancellationToken))
            .Where(wod => wod.Kind == WodKind.Daily).Select(wod => wod.Day)];
        List<Wod> copies = [];
        int skipped = 0;
        foreach (Wod wod in Ordered(source))
        {
            DateOnly day = wod.Day.AddDays(shift);
            if (wod.Kind == WodKind.Daily && !dailyTaken.Add(day))
            {
                skipped++;
                continue;
            }

            bool wholeDay = wod.OpensAt == box.StartOf(wod.Day) && wod.ClosesAt == box.StartOf(wod.Day.AddDays(1));
            DateTimeOffset opens = wholeDay ? box.StartOf(day) : box.StartOf(day) + (wod.OpensAt - box.StartOf(wod.Day));
            DateTimeOffset closes = wholeDay ? box.StartOf(day.AddDays(1)) : opens + (wod.ClosesAt - wod.OpensAt);
            Wod copy = Wod.Plan(boxId, day, opens, closes, wod.ToInput(), caller.UserId, now);
            wods.Add(copy);
            copies.Add(copy);
            if (day <= today.AddDays(1))
            {
                await notices.WodPublishedAsync(copy, caller.UserId, cancellationToken);
            }
        }

        accounts.Add(AuditEntry.Record(now, "wods_copied", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"{copies.Count} from {fromMonday:yyyy-MM-dd} to {toMonday:yyyy-MM-dd}"));
        await wods.SaveChangesAsync(cancellationToken);
        return Outcome.Success(new WeekCopy(copies, skipped));
    }

    /// <summary>
    /// The box's WODs to reuse: the latest of each title, newest first, found by part of the title. Up to 50, from the
    /// last 500 planned.
    /// </summary>
    public async Task<Outcome<IReadOnlyList<Wod>>> LibraryAsync(Caller caller, Guid boxId, string? search, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await access.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<IReadOnlyList<Wod>>(coach.Error!.Value);
        }

        string wanted = search?.Trim() ?? string.Empty;
        IReadOnlyList<Wod> recent = await wods.LatestOfBoxAsync(boxId, 500, cancellationToken);
        return Outcome.Success<IReadOnlyList<Wod>>([.. recent
            .Where(wod => wanted.Length == 0 || wod.Title.Contains(wanted, StringComparison.CurrentCultureIgnoreCase))
            .GroupBy(wod => wod.Title.Trim().ToUpperInvariant())
            .Select(same => same.OrderByDescending(wod => wod.Day).First())
            .OrderByDescending(wod => wod.Day)
            .Take(50)]);
    }

    /// <summary>Day by day, the daily WOD first, then by the time they open.</summary>
    private static List<Wod> Ordered(IEnumerable<Wod> list)
        => [.. list.OrderBy(wod => wod.Day).ThenBy(wod => wod.Kind).ThenBy(wod => wod.OpensAt).ThenBy(wod => wod.Title, StringComparer.CurrentCulture)];

    private async Task<bool> DailyTakenAsync(Guid boxId, DateOnly day, WodInput input, Guid? exceptWodId, CancellationToken cancellationToken)
        => input.Kind == WodKind.Daily
            && (await wods.OfBoxAsync(boxId, day, day, cancellationToken)).Any(other => other.Kind == WodKind.Daily && other.Id != exceptWodId);

    private async Task<Outcome<(BoxCaller Coach, Wod Wod)>> CoachAndWodAsync(Caller caller, Guid boxId, Guid wodId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await access.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<(BoxCaller, Wod)>(coach.Error!.Value);
        }

        Wod? wod = await wods.FindAsync(wodId, cancellationToken);
        return wod?.BoxId == boxId ? Outcome.Success((coach.Value!, wod)) : Outcome.Fail<(BoxCaller, Wod)>(AccountError.NotFound);
    }

    /// <summary>
    /// The plan's problems and the WOD's window: the whole day in the box without one, or the coach's, which must be
    /// given whole (open and close) and last between a quarter of an hour and two weeks. Within a year of today.
    /// </summary>
    private (List<string> Problems, WodWindow Window) Problems(Box box, DateOnly day, DateTimeOffset? opensAt, DateTimeOffset? closesAt, WodInput input)
    {
        List<string> problems = [.. Wod.Problems(input)];
        WodWindow window = new(day, box.StartOf(day), box.StartOf(day.AddDays(1)));
        if (opensAt is DateTimeOffset opens && closesAt is DateTimeOffset closes && Wod.IsValidWindow(opens, closes))
        {
            window = new WodWindow(box.DayAt(opens), opens, closes);
        }
        else if (opensAt is not null || closesAt is not null)
        {
            problems.Add("window");
        }

        DateOnly today = box.DayAt(timeProvider.GetUtcNow());
        if (Math.Abs(window.Day.DayNumber - today.DayNumber) > 366)
        {
            problems.Add("day");
        }

        return (problems, window);
    }

    private sealed record WodWindow(DateOnly Day, DateTimeOffset Opens, DateTimeOffset Closes);
}

/// <summary>What copying a week did: the WODs it planned and how many daily ones it left out because the day had one.</summary>
public sealed record WeekCopy(IReadOnlyList<Wod> Copied, int Skipped);

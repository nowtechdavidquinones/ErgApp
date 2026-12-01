using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Wods;

/// <summary>
/// A box's WODs: its members see them, its coaches plan, change and remove them. Once somebody has done a WOD its plan
/// cannot change (their results would no longer follow it); its title, notes and day can.
/// </summary>
public sealed class BoxWods(IWodStore wods, IAccountStore accounts, BoxAccess access, TimeProvider timeProvider)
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

        return Outcome.Success(await wods.OfBoxAsync(boxId, first, last, cancellationToken));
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
        if (problems.Count > 0)
        {
            return Outcome.Fail<Wod>(AccountError.InvalidWod, problems);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        Wod wod = Wod.Plan(boxId, window.Day, window.Opens, window.Closes, input, caller.UserId, now);
        wods.Add(wod);
        accounts.Add(AuditEntry.Record(now, "wod_created", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"wod {wod.Id} for {day:yyyy-MM-dd}"));
        await wods.SaveChangesAsync(cancellationToken);
        return Outcome.Success(wod);
    }

    /// <summary>
    /// Changes a WOD. Once somebody has done it, its plan cannot change, and its window can only change in a way that
    /// still holds every result already done for it (it can be extended, for instance).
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
        if (problems.Count > 0)
        {
            return Outcome.Fail<Wod>(AccountError.InvalidWod, problems);
        }

        IReadOnlyList<WorkoutResult> done = await wods.ResultsOfAsync(wodId, cancellationToken);
        if (done.Count > 0 && (!wod.HasSamePlan(input) || done.Any(result => result.StartedAt < window.Opens || result.StartedAt >= window.Closes)))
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

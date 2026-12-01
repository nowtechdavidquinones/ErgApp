using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;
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

    public async Task<Outcome<Wod>> CreateAsync(Caller caller, Guid boxId, DateOnly day, WodInput input, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await access.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<Wod>(coach.Error!.Value);
        }

        List<string> problems = Problems(coach.Value!.Box, day, input);
        if (problems.Count > 0)
        {
            return Outcome.Fail<Wod>(AccountError.InvalidWod, problems);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        Wod wod = Wod.Plan(boxId, day, input, caller.UserId, now);
        wods.Add(wod);
        accounts.Add(AuditEntry.Record(now, "wod_created", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"wod {wod.Id} for {day:yyyy-MM-dd}"));
        await wods.SaveChangesAsync(cancellationToken);
        return Outcome.Success(wod);
    }

    public async Task<Outcome<Wod>> ChangeAsync(Caller caller, Guid boxId, Guid wodId, DateOnly day, WodInput input, CancellationToken cancellationToken)
    {
        Outcome<(BoxCaller Coach, Wod Wod)> found = await CoachAndWodAsync(caller, boxId, wodId, cancellationToken);
        if (!found.Succeeded)
        {
            return Outcome.Fail<Wod>(found.Error!.Value);
        }

        (BoxCaller coach, Wod wod) = found.Value;
        List<string> problems = Problems(coach.Box, day, input);
        if (problems.Count > 0)
        {
            return Outcome.Fail<Wod>(AccountError.InvalidWod, problems);
        }

        if ((!wod.HasSamePlan(input) || day != wod.Day) && await wods.HasResultsAsync(wodId, cancellationToken))
        {
            return Outcome.Fail<Wod>(AccountError.WodHasResults);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        wod.Change(day, input, now);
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

    /// <summary>The plan's problems, and a day within a year of the box's today.</summary>
    private List<string> Problems(Box box, DateOnly day, WodInput input)
    {
        List<string> problems = [.. Wod.Problems(input)];
        DateOnly today = box.DayAt(timeProvider.GetUtcNow());
        if (Math.Abs(day.DayNumber - today.DayNumber) > 366)
        {
            problems.Add("day");
        }

        return problems;
    }
}

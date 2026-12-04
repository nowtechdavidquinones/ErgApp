using System.Security.Cryptography;

using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Inbox;
using ErgApp.Server.Application.Results;
using ErgApp.Server.Domain.Auditing;
using ErgApp.Server.Domain.Contests;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Contests;

/// <summary>
/// Contests between friends, outside any box: anyone signed in creates one and shares its code; whoever has the code
/// joins while it has not closed. Only those in it see it, and only its creator changes or removes it. Once somebody
/// has done it, its workout, rule for attempts and opening are frozen; its title and notes can be corrected and it can
/// close later.
/// </summary>
public sealed class FriendContests(IContestStore contests, IAccountStore accounts, ResultAccess access, NoticePoster notices, TimeProvider timeProvider)
{
    /// <summary>How long a closed contest stays in its people's list.</summary>
    public static readonly TimeSpan KeptAfterClosing = TimeSpan.FromDays(30);

    /// <summary>How many open or coming contests one person can have created at once.</summary>
    public const int MaximumOpenOwned = 20;

    /// <summary>Letters and digits nobody mixes up when reading them out (no 0/O, 1/I/L).</summary>
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public async Task<Outcome<IReadOnlyList<Contest>>> MineAsync(Caller caller, CancellationToken cancellationToken)
    {
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<IReadOnlyList<Contest>>(problem);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        IReadOnlyList<Contest> mine = await contests.OfMemberAsync(caller.UserId, now - KeptAfterClosing, cancellationToken);
        return Outcome.Success<IReadOnlyList<Contest>>([.. mine.OrderBy(contest => contest.IsClosedAt(now)).ThenBy(contest => contest.ClosesAt)]);
    }

    public async Task<Outcome<Contest>> GetAsync(Caller caller, Guid contestId, CancellationToken cancellationToken)
        => await MemberOfAsync(caller, contestId, cancellationToken);

    public async Task<Outcome<Contest>> CreateAsync(Caller caller, WodInput plan, DateTimeOffset opensAt, DateTimeOffset closesAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<Contest>(problem);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        List<string> problems = [.. Contest.Problems(plan, opensAt, closesAt)];
        if (closesAt <= now || opensAt > now.AddDays(366))
        {
            problems.Add("window");
        }

        if (await contests.OpenOwnedByAsync(caller.UserId, now, cancellationToken) >= MaximumOpenOwned)
        {
            problems.Add("too_many");
        }

        if (problems.Count > 0)
        {
            return Outcome.Fail<Contest>(AccountError.InvalidContest, [.. problems.Distinct()]);
        }

        Contest contest = Contest.Create(caller.UserId, await FreeCodeAsync(cancellationToken), opensAt, closesAt, plan, now);
        contests.Add(contest);
        Audit(caller, now, "contest_created", contest.Id);
        await contests.SaveChangesAsync(cancellationToken);
        return Outcome.Success(contest);
    }

    /// <summary>
    /// Shares a workout: a contest open from now for seven days, the best attempt counting, with a link for a day.
    /// It counts among the open contests its creator has.
    /// </summary>
    public async Task<Outcome<Contest>> ShareAsync(Caller caller, WodInput plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(plan);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<Contest>(problem);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        List<string> problems = [.. Wod.Problems(plan)];
        if (await contests.OpenOwnedByAsync(caller.UserId, now, cancellationToken) >= MaximumOpenOwned)
        {
            problems.Add("too_many");
        }

        if (problems.Count > 0)
        {
            return Outcome.Fail<Contest>(AccountError.InvalidContest, [.. problems.Distinct()]);
        }

        Contest contest = Contest.CreateShared(caller.UserId, await FreeCodeAsync(cancellationToken), await FreeInviteAsync(cancellationToken), plan, now);
        contests.Add(contest);
        Audit(caller, now, "contest_shared", contest.Id);
        await contests.SaveChangesAsync(cancellationToken);
        return Outcome.Success(contest);
    }

    /// <summary>A new link for a shared workout, only by its creator and while it is open: the last link stops working.</summary>
    public async Task<Outcome<Contest>> RenewInviteAsync(Caller caller, Guid contestId, CancellationToken cancellationToken)
    {
        Outcome<Contest> owned = await OwnedAsync(caller, contestId, cancellationToken);
        if (!owned.Succeeded)
        {
            return owned;
        }

        Contest contest = owned.Value!;
        DateTimeOffset now = timeProvider.GetUtcNow();
        if (!contest.IsShared)
        {
            return Outcome.Fail<Contest>(AccountError.Forbidden);
        }

        if (contest.IsClosedAt(now))
        {
            return Outcome.Fail<Contest>(AccountError.ContestClosed);
        }

        contest.Renew(await FreeInviteAsync(cancellationToken), now);
        Audit(caller, now, "contest_link_renewed", contestId);
        await contests.SaveChangesAsync(cancellationToken);
        return Outcome.Success(contest);
    }

    /// <summary>
    /// Joins a shared workout through its link; a link that is wrong, replaced or run out is simply not found or
    /// closed, never a hint about others.
    /// </summary>
    public async Task<Outcome<Contest>> JoinByInviteAsync(Caller caller, string? invite, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<Contest>(problem);
        }

        string normalized = NormalizeInvite(invite);
        Contest? contest = normalized.Length == Contest.InviteLength ? await contests.FindByInviteAsync(normalized, cancellationToken) : null;
        if (contest is null)
        {
            return Outcome.Fail<Contest>(AccountError.NotFound);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        if (contest.HasMember(caller.UserId))
        {
            return Outcome.Success(contest);
        }

        if (!contest.Admits(normalized, now))
        {
            return Outcome.Fail<Contest>(AccountError.ContestClosed);
        }

        return await AddMemberAsync(caller, contest, now, cancellationToken);
    }

    /// <summary>What the link page may say about a link without anyone signed in: the workout's title, while it lets people in.</summary>
    public async Task<string?> TitleOfInviteAsync(string? invite, CancellationToken cancellationToken)
    {
        string normalized = NormalizeInvite(invite);
        Contest? contest = normalized.Length == Contest.InviteLength ? await contests.FindByInviteAsync(normalized, cancellationToken) : null;
        return contest is not null && contest.Admits(normalized, timeProvider.GetUtcNow()) ? contest.Title : null;
    }

    public async Task<Outcome<Contest>> ChangeAsync(Caller caller, Guid contestId, WodInput plan, DateTimeOffset opensAt, DateTimeOffset closesAt, CancellationToken cancellationToken)
    {
        Outcome<Contest> owned = await OwnedAsync(caller, contestId, cancellationToken);
        if (!owned.Succeeded)
        {
            return owned;
        }

        Contest contest = owned.Value!;
        List<string> problems = [.. Contest.Problems(plan, opensAt, closesAt)];
        if (!contest.KeepsSharedWindow(opensAt, closesAt))
        {
            problems.Add("window");
        }

        if (problems.Count > 0)
        {
            return Outcome.Fail<Contest>(AccountError.InvalidContest, [.. problems.Distinct()]);
        }

        if (contest.IsShared)
        {
            plan = plan with { Attempts = WodAttempts.Best };
        }

        IReadOnlyList<WorkoutResult> done = await contests.ResultsOfAsync(contestId, cancellationToken);
        if (done.Count > 0 && (!contest.HasSamePlan(plan) || !contest.AllowsWindowOnceDone(opensAt, closesAt)))
        {
            return Outcome.Fail<Contest>(AccountError.ContestHasResults);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        contest.Change(opensAt, closesAt, plan, now);
        Audit(caller, now, "contest_changed", contestId);
        await contests.SaveChangesAsync(cancellationToken);
        return Outcome.Success(contest);
    }

    public async Task<Outcome<bool>> DeleteAsync(Caller caller, Guid contestId, CancellationToken cancellationToken)
    {
        Outcome<Contest> owned = await OwnedAsync(caller, contestId, cancellationToken);
        if (!owned.Succeeded)
        {
            return Outcome.Fail<bool>(owned.Error!.Value);
        }

        await contests.RemoveAsync(owned.Value!, cancellationToken);
        Audit(caller, timeProvider.GetUtcNow(), "contest_deleted", contestId);
        await contests.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>Joins with the code a friend shared; a wrong code is simply not found, never a hint about others.</summary>
    public async Task<Outcome<Contest>> JoinAsync(Caller caller, string? code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<Contest>(problem);
        }

        string normalized = Normalize(code);
        Contest? contest = normalized.Length == Contest.CodeLength ? await contests.FindByCodeAsync(normalized, cancellationToken) : null;
        if (contest is null || contest.IsShared)
        {
            return Outcome.Fail<Contest>(AccountError.NotFound);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        if (contest.HasMember(caller.UserId))
        {
            return Outcome.Success(contest);
        }

        if (contest.IsClosedAt(now))
        {
            return Outcome.Fail<Contest>(AccountError.ContestClosed);
        }

        return await AddMemberAsync(caller, contest, now, cancellationToken);
    }

    private async Task<Outcome<Contest>> AddMemberAsync(Caller caller, Contest contest, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!contest.Join(caller.UserId, now))
        {
            return Outcome.Fail<Contest>(AccountError.ContestFull);
        }

        Audit(caller, now, "contest_joined", contest.Id);
        if (!contest.IsGlobal)
        {
            notices.ContestJoined(contest, caller.UserId);
        }
        await contests.SaveChangesAsync(cancellationToken);
        return Outcome.Success(contest);
    }

    /// <summary>Someone leaves a contest they did not create: their results stay theirs, outside its ranking.</summary>
    public async Task<Outcome<bool>> LeaveAsync(Caller caller, Guid contestId, CancellationToken cancellationToken)
    {
        Outcome<Contest> member = await MemberOfAsync(caller, contestId, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<bool>(member.Error!.Value);
        }

        if (!member.Value!.Leave(caller.UserId))
        {
            return Outcome.Fail<bool>(AccountError.Forbidden);
        }

        await contests.UnlinkResultsAsync(contestId, caller.UserId, cancellationToken);
        Audit(caller, timeProvider.GetUtcNow(), "contest_left", contestId);
        await contests.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>The contest if the caller is in it; to anyone else it does not exist.</summary>
    internal async Task<Outcome<Contest>> MemberOfAsync(Caller caller, Guid contestId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<Contest>(problem);
        }

        Contest? contest = await contests.FindAsync(contestId, cancellationToken);
        return contest is not null && contest.HasMember(caller.UserId) ? Outcome.Success(contest) : Outcome.Fail<Contest>(AccountError.NotFound);
    }

    private async Task<Outcome<Contest>> OwnedAsync(Caller caller, Guid contestId, CancellationToken cancellationToken)
    {
        Outcome<Contest> member = await MemberOfAsync(caller, contestId, cancellationToken);
        if (!member.Succeeded)
        {
            return member;
        }

        return member.Value!.IsOwnedBy(caller.UserId) ? member : Outcome.Fail<Contest>(AccountError.Forbidden);
    }

    internal async Task<string> FreeCodeAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            string code = RandomNumberGenerator.GetString(CodeAlphabet, Contest.CodeLength);
            if (await contests.FindByCodeAsync(code, cancellationToken) is null)
            {
                return code;
            }
        }
    }

    private async Task<string> FreeInviteAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            string invite = RandomNumberGenerator.GetString(CodeAlphabet, Contest.InviteLength);
            if (await contests.FindByInviteAsync(invite, cancellationToken) is null)
            {
                return invite;
            }
        }
    }

    /// <summary>A link's letters as they reach the server; anything but its alphabet makes it not found.</summary>
    private static string NormalizeInvite(string? invite)
    {
        string text = (invite ?? string.Empty).Trim().ToUpperInvariant();
        return text.Length == Contest.InviteLength && text.All(letter => CodeAlphabet.Contains(letter, StringComparison.Ordinal)) ? text : string.Empty;
    }

    /// <summary>Codes are read out and typed in: case, spaces and dashes do not matter.</summary>
    private static string Normalize(string? code)
        => new([.. (code ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).Take(Contest.CodeLength + 1)]);

    private void Audit(Caller caller, DateTimeOffset now, string action, Guid contestId)
        => accounts.Add(AuditEntry.Record(now, action, caller.UserId, null, caller.Client.IpAddress, caller.Client.Device, $"contest {contestId}"));
}

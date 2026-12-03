using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Wods;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Auditing;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Live;

/// <summary>
/// The box's live sessions as its coaches and managers run them: open one with a WOD (or a quick one with a new extra
/// WOD), prepare and start each start, share out the starts, add or take out athletes, pair and disconnect the box's
/// screens, and close it. Any active member sees the list and what the screen shows; only staff see the screens.
/// </summary>
public sealed class LiveControl(
    LiveSessions sessions,
    LiveBoard board,
    BoxAccess access,
    BoxWods boxWods,
    IWodStore wods,
    IAccountStore accounts)
{
    public static readonly TimeSpan QuickLasting = TimeSpan.FromHours(3);

    public async Task<Outcome<IReadOnlyList<LiveSummary>>> ListAsync(Caller caller, Guid boxId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Outcome<BoxCaller> member = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<IReadOnlyList<LiveSummary>>(member.Error!.Value);
        }

        return Outcome.Success(sessions.OfBox(boxId, session => new LiveSummary(
            session.Id,
            session.Wod.Id,
            session.Wod.Title,
            session.Mode,
            session.Phase,
            session.Participants.Count,
            session.Find(caller.UserId) is not null,
            session.OpenedAt)));
    }

    public async Task<Outcome<LiveSnapshot>> SnapshotAsync(Caller caller, Guid boxId, Guid sessionId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Outcome<BoxCaller> member = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<LiveSnapshot>(member.Error!.Value);
        }

        return InBox(sessionId, boxId)
            ? await AnswerAsync(sessionId, IsStaff(member.Value!.Membership), cancellationToken)
            : Outcome.Fail<LiveSnapshot>(AccountError.NotFound);
    }

    public async Task<Outcome<LiveSnapshot>> OpenAsync(Caller caller, Guid boxId, Guid wodId, LiveMode mode, int lanes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Outcome<BoxCaller> staff = await StaffAsync(caller, boxId, cancellationToken);
        if (!staff.Succeeded)
        {
            return Outcome.Fail<LiveSnapshot>(staff.Error!.Value);
        }

        IReadOnlyList<string> problems = LiveSession.Problems(mode, lanes);
        if (problems.Count > 0)
        {
            return Outcome.Fail<LiveSnapshot>(AccountError.InvalidLive, problems);
        }

        Wod? wod = await wods.FindAsync(wodId, cancellationToken);
        return wod?.BoxId == boxId ? await OpenOnAsync(caller, wod, mode, lanes, cancellationToken) : Outcome.Fail<LiveSnapshot>(AccountError.NotFound);
    }

    /// <summary>«Quick»: a new extra WOD open for a short while from now (one of the coach's saved workouts), and its live session.</summary>
    public async Task<Outcome<LiveSnapshot>> QuickAsync(Caller caller, Guid boxId, WodInput? input, LiveMode mode, int lanes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Outcome<BoxCaller> staff = await StaffAsync(caller, boxId, cancellationToken);
        if (!staff.Succeeded)
        {
            return Outcome.Fail<LiveSnapshot>(staff.Error!.Value);
        }

        if (input is null)
        {
            return Outcome.Fail<LiveSnapshot>(AccountError.InvalidWod, ["plan"]);
        }

        IReadOnlyList<string> problems = LiveSession.Problems(mode, lanes);
        if (problems.Count > 0)
        {
            return Outcome.Fail<LiveSnapshot>(AccountError.InvalidLive, problems);
        }

        DateTimeOffset now = sessions.Now;
        Outcome<Wod> created = await boxWods.CreateAsync(
            caller,
            boxId,
            DateOnly.FromDateTime(now.UtcDateTime),
            input with { Kind = WodKind.Extra },
            cancellationToken,
            now,
            now + QuickLasting);
        return created.Succeeded
            ? await OpenOnAsync(caller, created.Value!, mode, lanes, cancellationToken)
            : Outcome.Fail<LiveSnapshot>(created.Error!.Value, created.Details);
    }

    public Task<Outcome<LiveSnapshot>> PrepareAsync(Caller caller, Guid boxId, Guid sessionId, CancellationToken cancellationToken)
        => ActAsync(caller, boxId, sessionId, session => session.Prepare(), cancellationToken);

    public Task<Outcome<LiveSnapshot>> StartAsync(Caller caller, Guid boxId, Guid sessionId, CancellationToken cancellationToken)
        => ActAsync(caller, boxId, sessionId, session => session.Start(sessions.Now), cancellationToken);

    public Task<Outcome<LiveSnapshot>> FinishHeatAsync(Caller caller, Guid boxId, Guid sessionId, CancellationToken cancellationToken)
        => ActAsync(caller, boxId, sessionId, session => session.FinishHeat(), cancellationToken);

    public Task<Outcome<LiveSnapshot>> NextHeatAsync(Caller caller, Guid boxId, Guid sessionId, CancellationToken cancellationToken)
        => ActAsync(caller, boxId, sessionId, session => session.NextHeat(), cancellationToken);

    public Task<Outcome<LiveSnapshot>> AssignHeatsAsync(Caller caller, Guid boxId, Guid sessionId, IReadOnlyList<(Guid UserId, int Heat)> assignments, CancellationToken cancellationToken)
        => ActAsync(caller, boxId, sessionId, session => session.AssignHeats(assignments), cancellationToken);

    public Task<Outcome<LiveSnapshot>> AutoHeatsAsync(Caller caller, Guid boxId, Guid sessionId, bool byCategory, CancellationToken cancellationToken)
        => ActAsync(caller, boxId, sessionId, session => session.AutoHeats(byCategory), cancellationToken);

    public async Task<Outcome<LiveSnapshot>> CloseAsync(Caller caller, Guid boxId, Guid sessionId, CancellationToken cancellationToken)
    {
        Outcome<LiveSnapshot> closed = await ActAsync(caller, boxId, sessionId, session =>
        {
            session.Close(sessions.Now);
            return LiveProblem.None;
        }, cancellationToken);
        if (closed.Succeeded)
        {
            await AuditAsync(caller, boxId, "live_closed", $"live {sessionId}", cancellationToken);
        }

        return closed;
    }

    /// <summary>A coach puts an active member of the box in the session (someone without a phone at hand, for example).</summary>
    public async Task<Outcome<LiveSnapshot>> AddAsync(Caller caller, Guid boxId, Guid sessionId, Guid userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Outcome<BoxCaller> staff = await StaffAsync(caller, boxId, cancellationToken);
        if (!staff.Succeeded)
        {
            return Outcome.Fail<LiveSnapshot>(staff.Error!.Value);
        }

        Membership? membership = await accounts.FindMembershipAsync(boxId, userId, cancellationToken);
        UserAccount? user = membership is { IsActive: true } ? await accounts.FindUserAsync(userId, cancellationToken) : null;
        if (user is null || !InBox(sessionId, boxId))
        {
            return Outcome.Fail<LiveSnapshot>(AccountError.NotFound);
        }

        AthleteProfile? profile = await accounts.FindProfileAsync(userId, cancellationToken);
        Box box = staff.Value!.Box;
        Outcome<LiveSnapshot> added = await ActAsync(caller, boxId, sessionId, session => session.Join(
            userId,
            profile?.Nickname ?? user.DisplayName,
            profile?.Sex,
            profile?.AgeIn(sessions.Now.Year) is int age ? box.AgeBands.CodeOf(age) : null,
            sessions.Now), cancellationToken);
        if (added.Succeeded)
        {
            await AuditAsync(caller, boxId, "live_athlete_added", $"live {sessionId} user {userId}", cancellationToken);
        }

        return added;
    }

    public async Task<Outcome<LiveSnapshot>> RemoveAsync(Caller caller, Guid boxId, Guid sessionId, Guid userId, CancellationToken cancellationToken)
    {
        bool removed = false;
        Outcome<LiveSnapshot> outcome = await ActAsync(caller, boxId, sessionId, session =>
        {
            removed = session.Leave(userId);
            return LiveProblem.None;
        }, cancellationToken);
        if (outcome.Succeeded && !removed)
        {
            return Outcome.Fail<LiveSnapshot>(AccountError.NotFound);
        }

        if (outcome.Succeeded)
        {
            await AuditAsync(caller, boxId, "live_athlete_removed", $"live {sessionId} user {userId}", cancellationToken);
        }

        return outcome;
    }

    /// <summary>Pairs the box screen showing this code with the session: from then on it can only watch this session.</summary>
    public async Task<Outcome<ScreenView>> PairScreenAsync(Caller caller, Guid boxId, Guid sessionId, string? code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Outcome<BoxCaller> staff = await StaffAsync(caller, boxId, cancellationToken);
        if (!staff.Succeeded)
        {
            return Outcome.Fail<ScreenView>(staff.Error!.Value);
        }

        if (!sessions.TryWith(sessionId, session => (session.BoxId, session.IsClosed), out (Guid BoxId, bool IsClosed) found) || found.BoxId != boxId)
        {
            return Outcome.Fail<ScreenView>(AccountError.NotFound);
        }

        if (found.IsClosed)
        {
            return Outcome.Fail<ScreenView>(AccountError.LiveClosed);
        }

        if (sessions.Screens.CountOf(sessionId) >= LiveRules.MaximumScreens)
        {
            return Outcome.Fail<ScreenView>(AccountError.LiveFull, ["screens"]);
        }

        ScreenView? paired = sessions.Screens.Pair(code, sessionId);
        if (paired is null)
        {
            return Outcome.Fail<ScreenView>(AccountError.InvalidCode);
        }

        await AuditAsync(caller, boxId, "live_screen_paired", $"live {sessionId} screen {paired.Id}", cancellationToken);
        return Outcome.Success(paired);
    }

    public async Task<Outcome<bool>> DisconnectScreenAsync(Caller caller, Guid boxId, Guid sessionId, Guid screenId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Outcome<BoxCaller> staff = await StaffAsync(caller, boxId, cancellationToken);
        if (!staff.Succeeded)
        {
            return Outcome.Fail<bool>(staff.Error!.Value);
        }

        if (!InBox(sessionId, boxId) || !sessions.Screens.Disconnect(sessionId, screenId))
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        await AuditAsync(caller, boxId, "live_screen_disconnected", $"live {sessionId} screen {screenId}", cancellationToken);
        return Outcome.Success(true);
    }

    internal static AccountError ErrorOf(LiveProblem problem) => problem switch
    {
        LiveProblem.NotJoined => AccountError.LiveNotJoined,
        LiveProblem.Full => AccountError.LiveFull,
        LiveProblem.WrongPhase => AccountError.LiveState,
        LiveProblem.Closed => AccountError.LiveClosed,
        _ => AccountError.InvalidLive,
    };

    private static bool IsStaff(Membership membership) => membership.Has(BoxPermissions.Coach) || membership.Has(BoxPermissions.Manage);

    private async Task<Outcome<LiveSnapshot>> OpenOnAsync(Caller caller, Wod wod, LiveMode mode, int lanes, CancellationToken cancellationToken)
    {
        DateTimeOffset now = sessions.Now;
        if (!wod.IsOpenAt(now))
        {
            return Outcome.Fail<LiveSnapshot>(AccountError.InvalidLive, ["wod_not_open"]);
        }

        // Each live session goes with one WOD: opening it again gives the one already open.
        Guid? open = sessions.OfBox(wod.BoxId, session => (session.Id, WodId: session.Wod.Id, session.IsClosed))
            .Where(session => session.WodId == wod.Id && !session.IsClosed)
            .Select(session => (Guid?)session.Id)
            .FirstOrDefault();
        if (open is Guid existing)
        {
            return await AnswerAsync(existing, withScreens: true, cancellationToken);
        }

        LiveSession created = LiveSession.Open(wod, mode, lanes, caller.UserId, now);
        if (!sessions.TryAdd(created))
        {
            return Outcome.Fail<LiveSnapshot>(AccountError.LiveFull, ["box"]);
        }

        await AuditAsync(caller, wod.BoxId, "live_opened", $"live {created.Id} wod {wod.Id} {mode}", cancellationToken);
        return await AnswerAsync(created.Id, withScreens: true, cancellationToken);
    }

    private async Task<Outcome<LiveSnapshot>> ActAsync(Caller caller, Guid boxId, Guid sessionId, Func<LiveSession, LiveProblem> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Outcome<BoxCaller> staff = await StaffAsync(caller, boxId, cancellationToken);
        if (!staff.Succeeded)
        {
            return Outcome.Fail<LiveSnapshot>(staff.Error!.Value);
        }

        if (!sessions.TryWith(sessionId, session => session.BoxId == boxId ? action(session) : (LiveProblem?)null, out LiveProblem? problem) || problem is null)
        {
            return Outcome.Fail<LiveSnapshot>(AccountError.NotFound);
        }

        return problem == LiveProblem.None
            ? await AnswerAsync(sessionId, withScreens: true, cancellationToken)
            : Outcome.Fail<LiveSnapshot>(ErrorOf(problem.Value), problem == LiveProblem.InvalidHeats ? ["heats"] : null);
    }

    private async Task<Outcome<LiveSnapshot>> AnswerAsync(Guid sessionId, bool withScreens, CancellationToken cancellationToken)
    {
        LiveSnapshot? snapshot = await board.SnapshotAsync(sessionId, withScreens, cancellationToken);
        return snapshot is null ? Outcome.Fail<LiveSnapshot>(AccountError.NotFound) : Outcome.Success(snapshot);
    }

    private bool InBox(Guid sessionId, Guid boxId) => sessions.TryWith(sessionId, session => session.BoxId, out Guid found) && found == boxId;

    /// <summary>Coaches and managers run live sessions; anybody else in the box is refused, whatever the app shows.</summary>
    private async Task<Outcome<BoxCaller>> StaffAsync(Caller caller, Guid boxId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> member = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return member;
        }

        return IsStaff(member.Value!.Membership) ? member : Outcome.Fail<BoxCaller>(AccountError.Forbidden);
    }

    private async Task AuditAsync(Caller caller, Guid boxId, string action, string detail, CancellationToken cancellationToken)
    {
        accounts.Add(AuditEntry.Record(sessions.Now, action, caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, detail));
        await accounts.SaveChangesAsync(cancellationToken);
    }
}

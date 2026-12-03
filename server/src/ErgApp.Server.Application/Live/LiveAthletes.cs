using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Athletes;

namespace ErgApp.Server.Application.Live;

/// <summary>
/// An athlete in a live session: joins it from Home, says they are ready, and sends their numbers every second while
/// they train. Only active members of the session's box take part, each one only as themselves; a session of another
/// box does not exist for them. The membership is checked again every minute, so someone suspended stops at once.
/// </summary>
public sealed class LiveAthletes(LiveSessions sessions, BoxAccess access, IAccountStore accounts)
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(1);

    public async Task<Outcome<LiveMe>> JoinAsync(Caller caller, Guid sessionId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> member = await MemberAsync(caller, sessionId, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<LiveMe>(member.Error!.Value);
        }

        UserAccount? user = await accounts.FindUserAsync(caller.UserId, cancellationToken);
        if (user is null)
        {
            return Outcome.Fail<LiveMe>(AccountError.NotFound);
        }

        AthleteProfile? profile = await accounts.FindProfileAsync(caller.UserId, cancellationToken);
        Box box = member.Value!.Box;
        DateTimeOffset now = sessions.Now;
        return Act(sessionId, caller.UserId, session =>
        {
            LiveProblem problem = session.Join(
                caller.UserId,
                profile?.Nickname ?? user.DisplayName,
                profile?.Sex,
                profile?.AgeIn(now.Year) is int age ? box.AgeBands.CodeOf(age) : null,
                now);
            if (problem == LiveProblem.None)
            {
                session.Find(caller.UserId)!.CheckedAt = now;
            }

            return problem;
        });
    }

    public async Task<Outcome<bool>> LeaveAsync(Caller caller, Guid sessionId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> member = await MemberAsync(caller, sessionId, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<bool>(member.Error!.Value);
        }

        return sessions.TryWith(sessionId, session => session.Leave(caller.UserId), out bool left) && left
            ? Outcome.Success(true)
            : Outcome.Fail<bool>(AccountError.LiveNotJoined);
    }

    public async Task<Outcome<LiveMe>> ReadyAsync(Caller caller, Guid sessionId, bool ready, CancellationToken cancellationToken)
    {
        Outcome<bool> checkedIn = await StillMemberAsync(caller, sessionId, cancellationToken);
        return checkedIn.Succeeded
            ? Act(sessionId, caller.UserId, session => session.SetReady(caller.UserId, ready))
            : Outcome.Fail<LiveMe>(checkedIn.Error!.Value);
    }

    /// <summary>The athlete's numbers of this second; the answer says where the start is and whether they started too soon.</summary>
    public async Task<Outcome<LiveMe>> SampleAsync(Caller caller, Guid sessionId, LiveSample sample, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sample);
        IReadOnlyList<string> problems = sample.Problems();
        if (problems.Count > 0)
        {
            return Outcome.Fail<LiveMe>(AccountError.InvalidLive, problems);
        }

        Outcome<bool> checkedIn = await StillMemberAsync(caller, sessionId, cancellationToken);
        return checkedIn.Succeeded
            ? Act(sessionId, caller.UserId, session => session.Record(caller.UserId, sample, sessions.Now))
            : Outcome.Fail<LiveMe>(checkedIn.Error!.Value);
    }

    public async Task<Outcome<LiveMe>> MeAsync(Caller caller, Guid sessionId, CancellationToken cancellationToken)
    {
        Outcome<bool> checkedIn = await StillMemberAsync(caller, sessionId, cancellationToken);
        return checkedIn.Succeeded
            ? Act(sessionId, caller.UserId, session => session.Find(caller.UserId) is null ? LiveProblem.NotJoined : LiveProblem.None)
            : Outcome.Fail<LiveMe>(checkedIn.Error!.Value);
    }

    private Outcome<LiveMe> Act(Guid sessionId, Guid userId, Func<LiveSession, LiveProblem> action)
    {
        if (!sessions.TryWith(sessionId, session => (Problem: action(session), Me: MeOf(session, userId)), out (LiveProblem Problem, LiveMe? Me) done))
        {
            return Outcome.Fail<LiveMe>(AccountError.NotFound);
        }

        return done.Problem == LiveProblem.None && done.Me is not null
            ? Outcome.Success(done.Me)
            : Outcome.Fail<LiveMe>(LiveControl.ErrorOf(done.Problem == LiveProblem.None ? LiveProblem.NotJoined : done.Problem));
    }

    private LiveMe? MeOf(LiveSession session, Guid userId)
    {
        LiveParticipant? participant = session.Find(userId);
        return participant is null
            ? null
            : new LiveMe(
                session.Id,
                session.Wod.Id,
                session.Mode,
                session.Phase,
                sessions.Now,
                session.StartsAt,
                participant.Heat,
                session.CurrentHeat,
                session.IsTurnOf(participant),
                participant.Ready,
                participant.FalseStart);
    }

    /// <summary>The caller's membership of the session's box, checked now.</summary>
    private async Task<Outcome<BoxCaller>> MemberAsync(Caller caller, Guid sessionId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (!sessions.TryWith(sessionId, session => session.BoxId, out Guid boxId))
        {
            return Outcome.Fail<BoxCaller>(AccountError.NotFound);
        }

        return await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
    }

    /// <summary>
    /// For what comes every second: the membership checked when the athlete joined is checked again once a minute,
    /// and whoever is no longer an active member is taken out of the session.
    /// </summary>
    private async Task<Outcome<bool>> StillMemberAsync(Caller caller, Guid sessionId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        DateTimeOffset now = sessions.Now;
        if (!sessions.TryWith(sessionId, session => (session.BoxId, CheckedAt: session.Find(caller.UserId)?.CheckedAt), out (Guid BoxId, DateTimeOffset? CheckedAt) found))
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        if (found.CheckedAt is DateTimeOffset checkedAt && now - checkedAt < CheckEvery)
        {
            return Outcome.Success(true);
        }

        Outcome<BoxCaller> member = await access.RequireAsync(caller, found.BoxId, BoxPermissions.None, cancellationToken);
        sessions.TryWith(sessionId, session =>
        {
            if (!member.Succeeded)
            {
                return session.Leave(caller.UserId);
            }

            if (session.Find(caller.UserId) is LiveParticipant participant)
            {
                participant.CheckedAt = now;
            }

            return true;
        }, out _);
        return member.Succeeded ? Outcome.Success(true) : Outcome.Fail<bool>(member.Error!.Value);
    }
}

using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Challenges;
using ErgApp.Server.Application.Contests;
using ErgApp.Server.Application.Platform;
using ErgApp.Server.Application.Rankings;
using ErgApp.Server.Application.Results;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Auditing;
using ErgApp.Server.Domain.Challenges;
using ErgApp.Server.Domain.Contests;
using ErgApp.Server.Domain.Results;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.PlatformEvents;

/// <summary>
/// WODs and challenges for every box, set by the platform's admins. Any athlete sees them and signs up with a tap; only
/// those who signed up appear in their rankings (their names reach people of other boxes, so it is their choice), and
/// only results read from the monitor and signed by the phone count, since no coach of theirs reviews them. The
/// platform admins set them up, change and remove them, with a reason for the audit; they never see inside a box.
/// </summary>
public sealed class GlobalEvents(
    IContestStore contests,
    IChallengeStore challenges,
    IResultStore results,
    IAccountStore accounts,
    ResultAccess access,
    PlatformAccess platform,
    FriendContests friendContests,
    TimeProvider timeProvider)
{
    /// <summary>How long a finished event stays in the list.</summary>
    public static readonly TimeSpan KeptAfterClosing = TimeSpan.FromDays(30);

    /// <summary>The platform's days: global challenges start and end at midnight in Madrid.</summary>
    private static readonly TimeZoneInfo s_platformClock = TimeZoneInfo.FindSystemTimeZoneById(Box.DefaultTimeZone);

    public async Task<Outcome<GlobalEventsView>> ListAsync(Caller caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<GlobalEventsView>(problem);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        IReadOnlyList<Contest> wods = await contests.GlobalAsync(now - KeptAfterClosing, cancellationToken);
        IReadOnlyList<Challenge> open = await challenges.GlobalAsync(DayAt(now - KeptAfterClosing), cancellationToken);
        return Outcome.Success(new GlobalEventsView(
            [.. wods.Select(wod => new GlobalWod(wod, wod.HasMember(caller.UserId)))],
            [.. open.Select(challenge => new GlobalChallenge(challenge, challenge.HasMember(caller.UserId)))]));
    }

    public async Task<Outcome<Contest>> JoinWodAsync(Caller caller, Guid contestId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<Contest>(problem);
        }

        Contest? wod = await contests.FindAsync(contestId, cancellationToken);
        if (wod is not { IsGlobal: true })
        {
            return Outcome.Fail<Contest>(AccountError.NotFound);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        if (wod.HasMember(caller.UserId))
        {
            return Outcome.Success(wod);
        }

        if (wod.IsClosedAt(now))
        {
            return Outcome.Fail<Contest>(AccountError.ContestClosed);
        }

        if (!wod.Join(caller.UserId, now))
        {
            return Outcome.Fail<Contest>(AccountError.ContestFull);
        }

        Audit(caller, now, "global_wod_joined", $"contest {contestId}");
        await contests.SaveChangesAsync(cancellationToken);
        return Outcome.Success(wod);
    }

    public async Task<Outcome<bool>> JoinChallengeAsync(Caller caller, Guid challengeId, bool join, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<bool>(problem);
        }

        Challenge? challenge = await challenges.FindAsync(challengeId, cancellationToken);
        if (challenge is not { IsGlobal: true })
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        if (join && DayAt(now) > challenge.LastDay)
        {
            return Outcome.Fail<bool>(AccountError.ChallengeEnded);
        }

        bool changed = join ? challenge.Join(caller.UserId, now) : challenge.Leave(caller.UserId);
        if (changed)
        {
            Audit(caller, now, join ? "global_challenge_joined" : "global_challenge_left", $"challenge {challengeId}");
            await challenges.SaveChangesAsync(cancellationToken);
        }

        return Outcome.Success(changed);
    }

    /// <summary>
    /// The standings of a global challenge, for those in it: what each one did on its machines between its days, in
    /// any box or none, read from the monitor and signed by the phone; never what they hid or a coach took out.
    /// </summary>
    public async Task<Outcome<ChallengeStanding>> StandingAsync(Caller caller, Guid challengeId, RankingFilter filter, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(filter);
        if (await access.CallerProblemAsync(caller, cancellationToken) is AccountError problem)
        {
            return Outcome.Fail<ChallengeStanding>(problem);
        }

        if (!filter.IsValid || filter.Origin is not null || filter.Scaled is not null)
        {
            return Outcome.Fail<ChallengeStanding>(AccountError.InvalidFilter);
        }

        Challenge? challenge = await challenges.FindAsync(challengeId, cancellationToken);
        if (challenge is not { IsGlobal: true } || !challenge.HasMember(caller.UserId))
        {
            return Outcome.Fail<ChallengeStanding>(AccountError.NotFound);
        }

        IReadOnlyDictionary<Guid, Athlete> people = await AthletesAsync([.. challenge.Members.Select(member => member.UserId)], challenge.FirstDay.Year, cancellationToken);
        IReadOnlyList<WorkoutResult> counted = [.. (await results.OfUsersBetweenAsync([.. people.Keys], StartOf(challenge.FirstDay), StartOf(challenge.LastDay.AddDays(1)), cancellationToken))
            .Where(result => result is { Origin: ResultOrigin.Monitor, IsSigned: true, IsHidden: false, IsArchived: false } && result.Review != ResultReview.Disqualified)];
        Dictionary<Guid, Progress> progress = counted.GroupBy(result => result.UserId).ToDictionary(group => group.Key, group => ChallengeRanking.ProgressOf(challenge, group));
        List<(Athlete Athlete, Progress Progress)> standing = [.. progress
            .Where(entry => entry.Value.Total > 0 && filter.Fits(people[entry.Key], origin: null))
            .Select(entry => (people[entry.Key], entry.Value))
            .OrderByDescending(row => row.Item2.Total)
            .ThenBy(row => row.Item1.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
        IReadOnlyList<int> positions = Positions.Of(standing, (left, right) => left.Progress.Total == right.Progress.Total);
        List<ChallengeRankingRow> rows = [.. standing.Select((row, index) => new ChallengeRankingRow(positions[index], row.Athlete, row.Progress))];
        ChallengeRankingRow? mineInRanking = rows.FirstOrDefault(row => row.Athlete.UserId == caller.UserId);
        Progress mine = progress.TryGetValue(caller.UserId, out Progress? own) ? own : ChallengeRanking.ProgressOf(challenge, []);
        DateOnly today = DayAt(timeProvider.GetUtcNow());
        int daysLeft = today > challenge.LastDay ? 0 : challenge.LastDay.DayNumber - Math.Max(today.DayNumber, challenge.FirstDay.DayNumber) + 1;
        bool hidden = challenge.RankingHiddenOn(today);
        if (hidden)
        {
            rows = mineInRanking is null ? [] : [mineInRanking with { Position = 0 }];
            mineInRanking = null;
        }

        return Outcome.Success(new ChallengeStanding(challenge, rows, new ChallengeMine(mineInRanking?.Position, mine), daysLeft, hidden, AgeBands.Concept2));
    }

    public async Task<Outcome<Contest>> CreateWodAsync(Caller caller, WodInput plan, DateTimeOffset opensAt, DateTimeOffset closesAt, string? reason, CancellationToken cancellationToken)
    {
        Outcome<string> allowed = await AdminAsync(caller, reason, cancellationToken);
        if (!allowed.Succeeded)
        {
            return Outcome.Fail<Contest>(allowed.Error!.Value);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        List<string> problems = [.. Contest.Problems(plan, opensAt, closesAt)];
        if (closesAt <= now || opensAt > now.AddDays(366))
        {
            problems.Add("window");
        }

        if (problems.Count > 0)
        {
            return Outcome.Fail<Contest>(AccountError.InvalidContest, [.. problems.Distinct()]);
        }

        Contest wod = Contest.CreateGlobal(caller.UserId, await friendContests.FreeCodeAsync(cancellationToken), opensAt, closesAt, plan, now);
        contests.Add(wod);
        Audit(caller, now, "global_wod_created", $"contest {wod.Id}: {allowed.Value}");
        await contests.SaveChangesAsync(cancellationToken);
        return Outcome.Success(wod);
    }

    public async Task<Outcome<Contest>> ChangeWodAsync(Caller caller, Guid contestId, WodInput plan, DateTimeOffset opensAt, DateTimeOffset closesAt, string? reason, CancellationToken cancellationToken)
    {
        Outcome<string> allowed = await AdminAsync(caller, reason, cancellationToken);
        if (!allowed.Succeeded)
        {
            return Outcome.Fail<Contest>(allowed.Error!.Value);
        }

        Contest? wod = await contests.FindAsync(contestId, cancellationToken);
        if (wod is not { IsGlobal: true })
        {
            return Outcome.Fail<Contest>(AccountError.NotFound);
        }

        IReadOnlyList<string> problems = Contest.Problems(plan, opensAt, closesAt);
        if (problems.Count > 0)
        {
            return Outcome.Fail<Contest>(AccountError.InvalidContest, problems);
        }

        IReadOnlyList<WorkoutResult> done = await contests.ResultsOfAsync(contestId, cancellationToken);
        if (done.Count > 0 && (!wod.HasSamePlan(plan) || !wod.AllowsWindowOnceDone(opensAt, closesAt)))
        {
            return Outcome.Fail<Contest>(AccountError.ContestHasResults);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        wod.Change(opensAt, closesAt, plan, now);
        Audit(caller, now, "global_wod_changed", $"contest {contestId}: {allowed.Value}");
        await contests.SaveChangesAsync(cancellationToken);
        return Outcome.Success(wod);
    }

    public async Task<Outcome<bool>> DeleteWodAsync(Caller caller, Guid contestId, string? reason, CancellationToken cancellationToken)
    {
        Outcome<string> allowed = await AdminAsync(caller, reason, cancellationToken);
        if (!allowed.Succeeded)
        {
            return Outcome.Fail<bool>(allowed.Error!.Value);
        }

        Contest? wod = await contests.FindAsync(contestId, cancellationToken);
        if (wod is not { IsGlobal: true })
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        await contests.RemoveAsync(wod, cancellationToken);
        Audit(caller, timeProvider.GetUtcNow(), "global_wod_deleted", $"contest {contestId}: {allowed.Value}");
        await contests.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    public async Task<Outcome<Challenge>> SaveChallengeAsync(Caller caller, Guid? challengeId, ChallengeInput input, string? reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        Outcome<string> allowed = await AdminAsync(caller, reason, cancellationToken);
        if (!allowed.Succeeded)
        {
            return Outcome.Fail<Challenge>(allowed.Error!.Value);
        }

        IReadOnlyList<string> problems = Challenge.Problems(input);
        if (problems.Count > 0)
        {
            return Outcome.Fail<Challenge>(AccountError.InvalidChallenge, problems);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        Challenge challenge;
        if (challengeId is Guid id)
        {
            Challenge? existing = await challenges.FindAsync(id, cancellationToken);
            if (existing is not { IsGlobal: true })
            {
                return Outcome.Fail<Challenge>(AccountError.NotFound);
            }

            if (DayAt(now) >= existing.FirstDay && !existing.AllowsChangeOnceStarted(input))
            {
                return Outcome.Fail<Challenge>(AccountError.ChallengeStarted);
            }

            existing.Change(input, now);
            challenge = existing;
        }
        else
        {
            challenge = Challenge.OpenGlobal(input, caller.UserId, now);
            challenges.Add(challenge);
        }

        Audit(caller, now, challengeId is null ? "global_challenge_created" : "global_challenge_changed", $"challenge {challenge.Id}: {allowed.Value}");
        await challenges.SaveChangesAsync(cancellationToken);
        return Outcome.Success(challenge);
    }

    public async Task<Outcome<bool>> DeleteChallengeAsync(Caller caller, Guid challengeId, string? reason, CancellationToken cancellationToken)
    {
        Outcome<string> allowed = await AdminAsync(caller, reason, cancellationToken);
        if (!allowed.Succeeded)
        {
            return Outcome.Fail<bool>(allowed.Error!.Value);
        }

        Challenge? challenge = await challenges.FindAsync(challengeId, cancellationToken);
        if (challenge is not { IsGlobal: true })
        {
            return Outcome.Fail<bool>(AccountError.NotFound);
        }

        challenges.Remove(challenge);
        Audit(caller, timeProvider.GetUtcNow(), "global_challenge_deleted", $"challenge {challengeId}: {allowed.Value}");
        await challenges.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>A platform admin right now, with a reason for the audit; to anyone else these actions do not exist.</summary>
    public async Task<Outcome<string>> AdminAsync(Caller caller, string? reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        Outcome<UserAccount> admin = await platform.RequireAsync(caller, cancellationToken);
        if (!admin.Succeeded)
        {
            return Outcome.Fail<string>(admin.Error!.Value);
        }

        return PlatformAccess.Reason(reason) is string why ? Outcome.Success(why) : Outcome.Fail<string>(AccountError.ReasonRequired);
    }

    private async Task<IReadOnlyDictionary<Guid, Athlete>> AthletesAsync(IReadOnlyCollection<Guid> userIds, int year, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<Guid, string> names = await contests.NamesOfAsync(userIds, cancellationToken);
        Dictionary<Guid, AthleteProfile> profiles = (await accounts.ProfilesOfAsync(userIds, cancellationToken)).ToDictionary(profile => profile.UserId);
        return userIds.Where(names.ContainsKey).ToDictionary(
            userId => userId,
            userId => profiles.TryGetValue(userId, out AthleteProfile? profile)
                ? new Athlete(userId, names[userId], profile.Sex, profile.AgeIn(year) is int age ? AgeBands.Concept2.CodeOf(age) : null, profile.WeightClass)
                : new Athlete(userId, names[userId], null, null, null));
    }

    private static DateOnly DayAt(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, s_platformClock).DateTime);

    private static DateTimeOffset StartOf(DateOnly day)
    {
        DateTime midnight = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(midnight, s_platformClock.GetUtcOffset(midnight));
    }

    private void Audit(Caller caller, DateTimeOffset now, string action, string detail)
        => accounts.Add(AuditEntry.Record(now, action, caller.UserId, null, caller.Client.IpAddress, caller.Client.Device, detail));
}

public sealed record GlobalWod(Contest Wod, bool Joined);

public sealed record GlobalChallenge(Challenge Challenge, bool Joined);

public sealed record GlobalEventsView(IReadOnlyList<GlobalWod> Wods, IReadOnlyList<GlobalChallenge> Challenges);

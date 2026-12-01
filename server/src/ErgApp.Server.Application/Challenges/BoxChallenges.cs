using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;
using ErgApp.Server.Domain.Challenges;

namespace ErgApp.Server.Application.Challenges;

/// <summary>
/// A box's challenges: its members see them, its coaches set them up, change and remove them. Once a challenge has
/// started (its first day has come in the box), only its name and notes can change, and it can end later.
/// </summary>
public sealed class BoxChallenges(IChallengeStore challenges, IAccountStore accounts, BoxAccess access, TimeProvider timeProvider)
{
    public async Task<Outcome<IReadOnlyList<Challenge>>> ListAsync(Caller caller, Guid boxId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> member = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        return member.Succeeded
            ? Outcome.Success(await challenges.OfBoxAsync(boxId, cancellationToken))
            : Outcome.Fail<IReadOnlyList<Challenge>>(member.Error!.Value);
    }

    public async Task<Outcome<Challenge>> GetAsync(Caller caller, Guid boxId, Guid challengeId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> member = await access.RequireAsync(caller, boxId, BoxPermissions.None, cancellationToken);
        if (!member.Succeeded)
        {
            return Outcome.Fail<Challenge>(member.Error!.Value);
        }

        Challenge? challenge = await challenges.FindAsync(challengeId, cancellationToken);
        return challenge?.BoxId == boxId ? Outcome.Success(challenge) : Outcome.Fail<Challenge>(AccountError.NotFound);
    }

    public async Task<Outcome<Challenge>> CreateAsync(Caller caller, Guid boxId, ChallengeInput input, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await access.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<Challenge>(coach.Error!.Value);
        }

        IReadOnlyList<string> problems = Challenge.Problems(input);
        if (problems.Count > 0)
        {
            return Outcome.Fail<Challenge>(AccountError.InvalidChallenge, problems);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        Challenge challenge = Challenge.Open(boxId, input, caller.UserId, now);
        challenges.Add(challenge);
        accounts.Add(AuditEntry.Record(now, "challenge_created", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"challenge {challenge.Id}"));
        await challenges.SaveChangesAsync(cancellationToken);
        return Outcome.Success(challenge);
    }

    public async Task<Outcome<Challenge>> ChangeAsync(Caller caller, Guid boxId, Guid challengeId, ChallengeInput input, CancellationToken cancellationToken)
    {
        Outcome<Challenge> found = await CoachsAsync(caller, boxId, challengeId, cancellationToken);
        if (!found.Succeeded)
        {
            return found;
        }

        IReadOnlyList<string> problems = Challenge.Problems(input);
        if (problems.Count > 0)
        {
            return Outcome.Fail<Challenge>(AccountError.InvalidChallenge, problems);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        Challenge challenge = found.Value!;
        Box? box = await accounts.FindBoxAsync(boxId, cancellationToken);
        if (box is not null && box.DayAt(now) >= challenge.FirstDay && !challenge.AllowsChangeOnceStarted(input))
        {
            return Outcome.Fail<Challenge>(AccountError.ChallengeStarted);
        }

        challenge.Change(input, now);
        accounts.Add(AuditEntry.Record(now, "challenge_changed", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"challenge {challengeId}"));
        await challenges.SaveChangesAsync(cancellationToken);
        return found;
    }

    public async Task<Outcome<bool>> DeleteAsync(Caller caller, Guid boxId, Guid challengeId, CancellationToken cancellationToken)
    {
        Outcome<Challenge> found = await CoachsAsync(caller, boxId, challengeId, cancellationToken);
        if (!found.Succeeded)
        {
            return Outcome.Fail<bool>(found.Error!.Value);
        }

        challenges.Remove(found.Value!);
        accounts.Add(AuditEntry.Record(timeProvider.GetUtcNow(), "challenge_deleted", caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, $"challenge {challengeId}"));
        await challenges.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    private async Task<Outcome<Challenge>> CoachsAsync(Caller caller, Guid boxId, Guid challengeId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> coach = await access.RequireAsync(caller, boxId, BoxPermissions.Coach, cancellationToken);
        if (!coach.Succeeded)
        {
            return Outcome.Fail<Challenge>(coach.Error!.Value);
        }

        Challenge? challenge = await challenges.FindAsync(challengeId, cancellationToken);
        return challenge?.BoxId == boxId ? Outcome.Success(challenge) : Outcome.Fail<Challenge>(AccountError.NotFound);
    }
}

using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Athletes;

namespace ErgApp.Server.Application.Athletes;

/// <summary>The caller's own athlete profile; nobody else can change it.</summary>
public sealed class MyProfile(IAccountStore store, TimeProvider timeProvider)
{
    public async Task<Outcome<AthleteProfile>> GetAsync(Caller caller, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        if (await store.FindUserAsync(caller.UserId, cancellationToken) is null)
        {
            return Outcome.Fail<AthleteProfile>(AccountError.NotFound);
        }

        return Outcome.Success(await store.FindProfileAsync(caller.UserId, cancellationToken) ?? AthleteProfile.For(caller.UserId));
    }

    public async Task<Outcome<AthleteProfile>> ChangeAsync(Caller caller, Sex? sex, int? birthYear, WeightClass? weightClass, CancellationToken cancellationToken, string? nickname = null)
    {
        ArgumentNullException.ThrowIfNull(caller);
        UserAccount? user = await store.FindUserAsync(caller.UserId, cancellationToken);
        if (user is null)
        {
            return Outcome.Fail<AthleteProfile>(AccountError.NotFound);
        }

        if (user.MustChangePassword)
        {
            return Outcome.Fail<AthleteProfile>(AccountError.MustChangePassword);
        }

        int year = timeProvider.GetUtcNow().Year;
        IReadOnlyList<string> problems = AthleteProfile.Problems(sex, birthYear, weightClass, year, nickname);
        if (problems.Count > 0)
        {
            return Outcome.Fail<AthleteProfile>(AccountError.InvalidProfile, problems);
        }

        AthleteProfile? profile = await store.FindProfileAsync(caller.UserId, cancellationToken);
        if (profile is null)
        {
            profile = AthleteProfile.For(caller.UserId);
            store.Add(profile);
        }

        profile.Change(sex, birthYear, weightClass, year, nickname);
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(profile);
    }
}

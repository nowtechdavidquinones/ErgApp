using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Domain.Athletes;

namespace ErgApp.Server.Application.Rankings;

/// <summary>The box's current members with their ranking group in a given year. Who has left the box is not ranked.</summary>
public sealed class BoxAthletes(IAccountStore store)
{
    public async Task<IReadOnlyDictionary<Guid, Athlete>> OfBoxAsync(Guid boxId, int year, CancellationToken cancellationToken)
    {
        IReadOnlyList<BoxMember> members = await store.MembersOfAsync(boxId, cancellationToken);
        IReadOnlyList<AthleteProfile> profiles = await store.ProfilesOfAsync([.. members.Select(member => member.User.Id)], cancellationToken);
        Dictionary<Guid, AthleteProfile> byUser = profiles.ToDictionary(profile => profile.UserId);
        return members.ToDictionary(
            member => member.User.Id,
            member => byUser.TryGetValue(member.User.Id, out AthleteProfile? profile)
                ? new Athlete(member.User.Id, member.User.DisplayName, profile.Sex, profile.AgeGroupIn(year), profile.WeightClass)
                : new Athlete(member.User.Id, member.User.DisplayName, null, null, null));
    }
}

public static class Positions
{
    /// <summary>Positions for items already sorted best first: equal ones share a position, and the next one skips (1, 1, 3).</summary>
    public static IReadOnlyList<int> Of<T>(IReadOnlyList<T> sorted, Func<T, T, bool> ties)
    {
        ArgumentNullException.ThrowIfNull(sorted);
        ArgumentNullException.ThrowIfNull(ties);
        int[] positions = new int[sorted.Count];
        for (int index = 0; index < sorted.Count; index++)
        {
            positions[index] = index > 0 && ties(sorted[index - 1], sorted[index]) ? positions[index - 1] : index + 1;
        }

        return positions;
    }
}

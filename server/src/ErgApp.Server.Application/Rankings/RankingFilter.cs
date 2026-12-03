using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Application.Rankings;

/// <summary>Who to compare with, as the Concept2 rankings do: sex, age group, weight class, where the numbers come from, and Rx or scaled.</summary>
/// <param name="Scaled">Only Rx (false), only scaled (true), or both, Rx first (null).</param>
/// <param name="AgeBand">The code of one of the box's age groups («30-39»).</param>
public sealed record RankingFilter(Sex? Sex = null, string? AgeBand = null, WeightClass? WeightClass = null, ResultOrigin? Origin = null, bool? Scaled = null)
{
    public static RankingFilter Everyone { get; } = new();

    public bool IsValid
        => (Sex is null || Enum.IsDefined(Sex.Value)) && (AgeBand is null || AgeBands.LooksLikeCode(AgeBand))
            && (WeightClass is null || Enum.IsDefined(WeightClass.Value)) && (Origin is null || Enum.IsDefined(Origin.Value));

    /// <summary>Someone fits when they declared what the filter asks for; whoever did not say is left out of that filter.</summary>
    public bool Fits(Athlete athlete, ResultOrigin? origin)
    {
        ArgumentNullException.ThrowIfNull(athlete);
        return (Sex is null || athlete.Sex == Sex) && (AgeBand is null || athlete.AgeBand == AgeBand)
            && (WeightClass is null || athlete.WeightClass == WeightClass) && (Origin is null || origin == Origin);
    }

    /// <summary>Whether a result done scaled (or as prescribed) is in the division the filter asks for.</summary>
    public bool FitsDivision(bool scaled) => Scaled is null || Scaled == scaled;
}

/// <summary>
/// A member of the box as a ranking shows them: name and the box's age group, never their year of birth; and the
/// nickname the box's screen shows instead of the name.
/// </summary>
public sealed record Athlete(Guid UserId, string DisplayName, Sex? Sex, string? AgeBand, WeightClass? WeightClass, string? Nickname = null)
{
    /// <summary>The name on the box's screen: the nickname, or the name when there is none.</summary>
    public string ScreenName => Nickname ?? DisplayName;
}

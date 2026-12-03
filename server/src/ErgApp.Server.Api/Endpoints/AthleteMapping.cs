using ErgApp.Contracts.V1.Athletes;
using ErgApp.Server.Domain.Athletes;

namespace ErgApp.Server.Api.Endpoints;

/// <summary>Between the contract's words and the server's types; an unknown word becomes a value the checks refuse.</summary>
internal static class AthleteMapping
{
    private const int Unknown = -1;

    public static Sex? ToSex(string? sex) => sex switch
    {
        null or "" => null,
        Sexes.Female => Sex.Female,
        Sexes.Male => Sex.Male,
        _ => (Sex)Unknown,
    };

    public static WeightClass? ToWeightClass(string? weight) => weight switch
    {
        null or "" => null,
        WeightClasses.Light => WeightClass.Light,
        WeightClasses.Heavy => WeightClass.Heavy,
        _ => (WeightClass)Unknown,
    };

    /// <summary>The code of an age group as the filter sent it («30-39»); empty for everyone. Its shape is checked with the filter.</summary>
    public static string? ToAgeBand(string? age) => string.IsNullOrEmpty(age) ? null : age;

    public static string? From(Sex? sex) => sex switch
    {
        Sex.Female => Sexes.Female,
        Sex.Male => Sexes.Male,
        _ => null,
    };

    public static string? From(WeightClass? weight) => weight switch
    {
        WeightClass.Light => WeightClasses.Light,
        WeightClass.Heavy => WeightClasses.Heavy,
        _ => null,
    };

    public static AthleteProfileDto ToDto(AthleteProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return new AthleteProfileDto(From(profile.Sex), profile.BirthYear, From(profile.WeightClass), profile.Nickname);
    }
}

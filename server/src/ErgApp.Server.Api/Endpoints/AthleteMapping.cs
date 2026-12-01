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

    public static AgeGroup? ToAgeGroup(string? age) => age switch
    {
        null or "" => null,
        AgeGroupCodes.Under19 => AgeGroup.Under19,
        AgeGroupCodes.From19To29 => AgeGroup.From19To29,
        AgeGroupCodes.From30To39 => AgeGroup.From30To39,
        AgeGroupCodes.From40To49 => AgeGroup.From40To49,
        AgeGroupCodes.From50To59 => AgeGroup.From50To59,
        AgeGroupCodes.From60To69 => AgeGroup.From60To69,
        AgeGroupCodes.From70 => AgeGroup.From70,
        _ => (AgeGroup)Unknown,
    };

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

    public static string? From(AgeGroup? age) => age switch
    {
        AgeGroup.Under19 => AgeGroupCodes.Under19,
        AgeGroup.From19To29 => AgeGroupCodes.From19To29,
        AgeGroup.From30To39 => AgeGroupCodes.From30To39,
        AgeGroup.From40To49 => AgeGroupCodes.From40To49,
        AgeGroup.From50To59 => AgeGroupCodes.From50To59,
        AgeGroup.From60To69 => AgeGroupCodes.From60To69,
        AgeGroup.From70 => AgeGroupCodes.From70,
        _ => null,
    };

    public static AthleteProfileDto ToDto(AthleteProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return new AthleteProfileDto(From(profile.Sex), profile.BirthYear, From(profile.WeightClass));
    }
}

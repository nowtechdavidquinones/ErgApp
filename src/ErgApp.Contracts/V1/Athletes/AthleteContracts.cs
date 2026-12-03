namespace ErgApp.Contracts.V1.Athletes;

/// <summary>
/// What I say about myself to be ranked with my peers. All optional: <see cref="Sex"/> is <see cref="Sexes"/>,
/// <see cref="WeightClass"/> is <see cref="WeightClasses"/>. Others only ever see the group (for example «H 40–49 ·
/// pesado»), never the year. <see cref="Nickname"/> is what the box's screen shows instead of my name (up to 20
/// characters): sent null it stays as it was, sent empty it is taken away.
/// </summary>
public sealed record AthleteProfileDto(string? Sex, int? BirthYear, string? WeightClass, string? Nickname = null);

public static class Sexes
{
    public const string Female = "female";
    public const string Male = "male";
}

public static class WeightClasses
{
    public const string Light = "light";
    public const string Heavy = "heavy";
}

public static class AgeGroupCodes
{
    public const string Under19 = "u19";
    public const string From19To29 = "19-29";
    public const string From30To39 = "30-39";
    public const string From40To49 = "40-49";
    public const string From50To59 = "50-59";
    public const string From60To69 = "60-69";
    public const string From70 = "70+";
}

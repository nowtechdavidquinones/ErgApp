namespace ErgApp.Server.Domain.Athletes;

/// <summary>
/// What the person says about themselves to be ranked with their peers, as on the Concept2 rankings: sex, year of
/// birth and weight class. All optional; nothing more precise is kept (no birth date, no weight).
/// </summary>
public sealed class AthleteProfile
{
    private AthleteProfile(Guid userId)
    {
        UserId = userId;
    }

    public Guid UserId { get; private set; }

    public Sex? Sex { get; private set; }

    public int? BirthYear { get; private set; }

    public WeightClass? WeightClass { get; private set; }

    public static AthleteProfile For(Guid userId) => new(userId);

    /// <summary>Why the values cannot be kept; empty when they can.</summary>
    public static IReadOnlyList<string> Problems(Sex? sex, int? birthYear, WeightClass? weightClass, int currentYear)
    {
        List<string> problems = [];
        if (sex is Sex given && !Enum.IsDefined(given))
        {
            problems.Add("sex");
        }

        if (birthYear is int year && (year < currentYear - 100 || year > currentYear - 5))
        {
            problems.Add("birth_year");
        }

        if (weightClass is WeightClass weight && !Enum.IsDefined(weight))
        {
            problems.Add("weight_class");
        }

        return problems;
    }

    public void Change(Sex? sex, int? birthYear, WeightClass? weightClass, int currentYear)
    {
        if (Problems(sex, birthYear, weightClass, currentYear).Count > 0)
        {
            throw new ArgumentException("The profile values are not valid.");
        }

        Sex = sex;
        BirthYear = birthYear;
        WeightClass = weightClass;
    }

    /// <summary>The age reached in a given year, as the Concept2 rankings count it; null when the year of birth is unknown.</summary>
    public int? AgeIn(int year) => BirthYear is int born ? year - born : null;
}

public enum Sex
{
    Female = 0,
    Male = 1,
}

/// <summary>Concept2's lightweight: up to 61.5 kg for women and 75 kg for men; heavyweight above. Declared, not weighed.</summary>
public enum WeightClass
{
    Light = 0,
    Heavy = 1,
}



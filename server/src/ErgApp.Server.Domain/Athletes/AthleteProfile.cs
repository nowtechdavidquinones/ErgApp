namespace ErgApp.Server.Domain.Athletes;

/// <summary>
/// What the person says about themselves to be ranked with their peers, as on the Concept2 rankings: sex, year of
/// birth and weight class; and the nickname the box's screen shows instead of their name. All optional; nothing more
/// precise is kept (no birth date, no weight).
/// </summary>
public sealed class AthleteProfile
{
    public const int MaximumNicknameLength = 20;

    private AthleteProfile(Guid userId)
    {
        UserId = userId;
    }

    public Guid UserId { get; private set; }

    public Sex? Sex { get; private set; }

    public int? BirthYear { get; private set; }

    public WeightClass? WeightClass { get; private set; }

    /// <summary>What the box's screen calls them; their name when they have none.</summary>
    public string? Nickname { get; private set; }

    public static AthleteProfile For(Guid userId) => new(userId);

    /// <summary>Why the values cannot be kept; empty when they can.</summary>
    public static IReadOnlyList<string> Problems(Sex? sex, int? birthYear, WeightClass? weightClass, int currentYear, string? nickname = null)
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

        if (nickname is not null && CleanNickname(nickname) is { } clean && (clean.Length > MaximumNicknameLength || clean.Any(char.IsControl)))
        {
            problems.Add("nickname");
        }

        return problems;
    }

    /// <summary>
    /// Changes the profile. A null nickname leaves the one it has (an older app does not send it); an empty one takes it away.
    /// </summary>
    public void Change(Sex? sex, int? birthYear, WeightClass? weightClass, int currentYear, string? nickname = null)
    {
        if (Problems(sex, birthYear, weightClass, currentYear, nickname).Count > 0)
        {
            throw new ArgumentException("The profile values are not valid.");
        }

        Sex = sex;
        BirthYear = birthYear;
        WeightClass = weightClass;
        if (nickname is not null)
        {
            Nickname = CleanNickname(nickname);
        }
    }

    /// <summary>The age reached in a given year, as the Concept2 rankings count it; null when the year of birth is unknown.</summary>
    public int? AgeIn(int year) => BirthYear is int born ? year - born : null;

    /// <summary>Trimmed, with each run of spaces made one; null when nothing is left.</summary>
    private static string? CleanNickname(string nickname)
    {
        string clean = string.Join(' ', nickname.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return clean.Length == 0 ? null : clean;
    }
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



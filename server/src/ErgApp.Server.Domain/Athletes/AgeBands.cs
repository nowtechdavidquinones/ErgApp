using System.Globalization;
using System.Text.RegularExpressions;

namespace ErgApp.Server.Domain.Athletes;

/// <summary>
/// How a box groups ages in its rankings: the ages where a new group starts. Concept2's by default (under 19, 19-29,
/// 30-39… 70 and over); a box can choose its own, such as ErgZone's (19 or less, 20-29… 60 and over). A group is
/// named by a short code («u19», «30-39», «70+») that the rankings and their filters use.
/// </summary>
public sealed partial record AgeBands
{
    public const int MostLimits = 10;
    public const int YoungestLimit = 10;
    public const int OldestLimit = 99;

    private AgeBands(IReadOnlyList<int> limits) => Limits = limits;

    public static AgeBands Concept2 { get; } = new([19, 30, 40, 50, 60, 70]);

    /// <summary>The ages where each group after the first starts, from youngest to oldest.</summary>
    public IReadOnlyList<int> Limits { get; }

    /// <summary>The groups' codes, youngest first.</summary>
    public IReadOnlyList<string> Codes =>
    [
        $"u{Limits[0]}",
        .. Limits.Zip(Limits.Skip(1)).Select(pair => $"{pair.First}-{pair.Second - 1}"),
        $"{Limits[^1]}+",
    ];

    /// <summary>As the box keeps it: the limits separated by commas.</summary>
    public string Stored => string.Join(',', Limits.Select(limit => limit.ToString(CultureInfo.InvariantCulture)));

    public bool IsConcept2 => Limits.SequenceEqual(Concept2.Limits);

    /// <summary>From one to ten ages, each from 10 to 99, every one older than the one before.</summary>
    public static bool AreValid(IReadOnlyList<int>? limits)
        => limits is { Count: > 0 and <= MostLimits }
            && limits.All(limit => limit is >= YoungestLimit and <= OldestLimit)
            && limits.Zip(limits.Skip(1)).All(pair => pair.First < pair.Second);

    public static AgeBands Of(IReadOnlyList<int> limits)
        => AreValid(limits) ? new AgeBands([.. limits]) : throw new ArgumentException("The ages must be from 1 to 10, each from 10 to 99, every one older than the one before.", nameof(limits));

    /// <summary>What a box keeps, back to its groups; anything unreadable is Concept2's.</summary>
    public static AgeBands Parse(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return Concept2;
        }

        List<int> limits = [];
        foreach (string part in stored.Split(','))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int limit))
            {
                return Concept2;
            }

            limits.Add(limit);
        }

        return AreValid(limits) ? new AgeBands(limits) : Concept2;
    }

    /// <summary>The code of the group an age falls in.</summary>
    public string CodeOf(int age)
    {
        int index = Limits.Count(limit => age >= limit);
        return Codes[index];
    }

    /// <summary>Whether some text is shaped like a group's code (any box's); used to check a filter before ranking.</summary>
    public static bool LooksLikeCode(string? code) => code is not null && CodePattern().IsMatch(code);

    public bool Equals(AgeBands? other) => other is not null && Limits.SequenceEqual(other.Limits);

    public override int GetHashCode() => Stored.GetHashCode(StringComparison.Ordinal);

    [GeneratedRegex(@"^(u\d{2}|\d{2}-\d{2}|\d{2}\+)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex CodePattern();
}

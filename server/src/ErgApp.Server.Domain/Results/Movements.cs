using System.Text.RegularExpressions;

namespace ErgApp.Server.Domain.Results;

/// <summary>
/// The code of a movement off the machines (the app's catalogue: burpee, snatch, toes_to_bar...): kept as it comes,
/// short lowercase words with underscores, so a newer app's movements are accepted too.
/// </summary>
public static partial class Movements
{
    public const int MaximumCodeLength = 32;
    public const double MaximumLoadKilograms = 500;

    public static bool IsCode(string? code) => code is null || (code.Length <= MaximumCodeLength && CodePattern().IsMatch(code));

    [GeneratedRegex("^[a-z][a-z_]*$")]
    private static partial Regex CodePattern();
}

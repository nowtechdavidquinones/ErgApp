using System.Globalization;

namespace ErgApp.Contracts.V1.Results;

/// <summary>
/// How a segment's strokes went, in whole numbers: drive length in millimetres, forces in newtons, the drive and the
/// recovery in milliseconds, the work of a stroke in joules and the average shape of the pull in thousandths of its
/// peak (none, or <see cref="StrokeTechniques.CurvePoints"/> of them).
/// </summary>
public sealed record StrokeTechniqueValues(
    int Strokes,
    int DriveLengthMillimeters,
    int AverageForceNewtons,
    int PeakForceNewtons,
    int MaximumForceNewtons,
    int DriveMs,
    int RecoveryMs,
    int WorkJoules,
    IReadOnlyList<int> CurveThousandths);

/// <summary>
/// The stroke technique of a segment as it travels and is kept: one short line of numbers with its version first
/// (<c>1|42|1430|520|900|990|800|1920|745|0,98,…</c>). Reading it back is bounded in every way, so a line that is not
/// one, or holds impossible numbers, is simply not a technique. It is not part of the result's signature: no score or
/// ranking depends on it.
/// </summary>
public static class StrokeTechniques
{
    public const int CurvePoints = 32;
    public const int LongestText = 512;
    private const string Version = "1";
    private const char Separator = '|';
    private const char CurveSeparator = ',';

    public static string Encode(StrokeTechniqueValues technique)
    {
        ArgumentNullException.ThrowIfNull(technique);
        IEnumerable<int> numbers = [technique.Strokes, technique.DriveLengthMillimeters, technique.AverageForceNewtons, technique.PeakForceNewtons, technique.MaximumForceNewtons, technique.DriveMs, technique.RecoveryMs, technique.WorkJoules];
        string curve = string.Join(CurveSeparator, technique.CurveThousandths.Select(point => point.ToString(CultureInfo.InvariantCulture)));
        return string.Join(Separator, [Version, .. numbers.Select(number => number.ToString(CultureInfo.InvariantCulture)), curve]);
    }

    public static bool TryDecode(string? text, out StrokeTechniqueValues technique)
    {
        technique = null!;
        if (string.IsNullOrEmpty(text) || text.Length > LongestText)
        {
            return false;
        }

        string[] parts = text.Split(Separator);
        if (parts.Length != 10 || parts[0] != Version)
        {
            return false;
        }

        int[] numbers = new int[8];
        for (int index = 0; index < numbers.Length; index++)
        {
            if (!int.TryParse(parts[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index]))
            {
                return false;
            }
        }

        List<int> curve = [];
        if (parts[9].Length > 0)
        {
            foreach (string point in parts[9].Split(CurveSeparator))
            {
                if (!int.TryParse(point, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value > 1000)
                {
                    return false;
                }

                curve.Add(value);
            }
        }

        StrokeTechniqueValues read = new(numbers[0], numbers[1], numbers[2], numbers[3], numbers[4], numbers[5], numbers[6], numbers[7], curve);
        if (!IsPossible(read))
        {
            return false;
        }

        technique = read;
        return true;
    }

    /// <summary>Numbers a person on a Concept2 machine can make; anything else is not a technique.</summary>
    private static bool IsPossible(StrokeTechniqueValues technique)
        => technique.Strokes is >= 1 and <= 100_000
            && technique.DriveLengthMillimeters <= 3_000
            && technique.AverageForceNewtons <= 5_000
            && technique.PeakForceNewtons <= 10_000
            && technique.MaximumForceNewtons <= 10_000
            && technique.DriveMs <= 10_000
            && technique.RecoveryMs <= 20_000
            && technique.WorkJoules <= 20_000
            && technique.CurveThousandths.Count is 0 or CurvePoints;
}

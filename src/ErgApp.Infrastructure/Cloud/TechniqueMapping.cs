using ErgApp.Contracts.V1.Results;
using ErgApp.Domain.Results;

namespace ErgApp.Infrastructure.Cloud;

/// <summary>A segment's stroke technique to and from the line it travels in, in whole millimetres, newtons, milliseconds and joules.</summary>
internal static class TechniqueMapping
{
    public static string? ToText(StrokeTechnique? technique)
    {
        if (technique is null)
        {
            return null;
        }

        string text = StrokeTechniques.Encode(new StrokeTechniqueValues(
            technique.Strokes,
            Whole(technique.DriveLengthMeters * 1000),
            Whole(technique.AverageForceNewtons),
            Whole(technique.PeakForceNewtons),
            Whole(technique.MaximumForceNewtons),
            Whole(technique.DriveTime.TotalMilliseconds),
            Whole(technique.RecoveryTime.TotalMilliseconds),
            Whole(technique.WorkJoules),
            [.. technique.ForceCurve.Select(point => Whole(point * 1000))]));

        // What the server would not take is not sent: the result goes up all the same.
        return StrokeTechniques.TryDecode(text, out _) ? text : null;
    }

    public static StrokeTechnique? FromText(string? text)
    {
        if (!StrokeTechniques.TryDecode(text, out StrokeTechniqueValues values))
        {
            return null;
        }

        try
        {
            return new StrokeTechnique(
                values.Strokes,
                values.DriveLengthMillimeters / 1000.0,
                values.AverageForceNewtons,
                values.PeakForceNewtons,
                values.MaximumForceNewtons,
                TimeSpan.FromMilliseconds(values.DriveMs),
                TimeSpan.FromMilliseconds(values.RecoveryMs),
                values.WorkJoules,
                values.CurveThousandths.Count == 0 ? null : [.. values.CurveThousandths.Select(point => point / 1000.0)]);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static int Whole(double value) => (int)Math.Round(Math.Max(0, value), MidpointRounding.AwayFromZero);
}

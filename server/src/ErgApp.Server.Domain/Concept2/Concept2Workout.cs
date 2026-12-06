using System.Globalization;

using ErgApp.Server.Domain.Athletes;
using ErgApp.Server.Domain.Results;

namespace ErgApp.Server.Domain.Concept2;

/// <summary>
/// A result as the Concept2 Logbook takes it. Only what a PM5 measured goes up: a workout finished whole, every piece
/// on the same machine (rower, SkiErg or BikeErg) with a target. Running, stations, a mix of machines, an AMRAP, one
/// typed in by hand or cut short stay in Splitbox. Times are in tenths of a second and distances in meters; for
/// intervals both count the work only, and the rests go apart.
/// </summary>
public sealed record Concept2Workout(
    string Type,
    string Date,
    string TimeZone,
    int Distance,
    int Time,
    string? WeightClass,
    string WorkoutType,
    int? StrokeRate,
    int? HeartRateAverage,
    int? HeartRateMaximum,
    int? StrokeCount,
    int CaloriesTotal,
    int? DragFactor,
    int? RestTime,
    IReadOnlyList<Concept2Interval> Intervals,
    string Comments)
{
    public const string NotFromMonitor = "not_from_monitor";
    public const string NotWhole = "not_whole";
    public const string NotOnOneMachine = "not_one_machine";
    public const string NoTarget = "no_target";
    public const string Amrap = "amrap";

    /// <summary>Why a result does not go to the Logbook, or none when it can.</summary>
    public static string? WhyNot(WorkoutResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Origin != ResultOrigin.Monitor)
        {
            return NotFromMonitor;
        }

        if (!result.IsFinished || result.IsInterrupted || result.Segments.Count == 0 || result.Segments.Any(segment => segment.IsPartial))
        {
            return NotWhole;
        }

        if (result.Scoring == ResultScoring.Amrap)
        {
            return Amrap;
        }

        if (result.Segments.Any(segment => segment.Machine is null || segment.Movement is not null || segment.Activity is not null)
            || result.Segments.Select(segment => segment.Machine).Distinct().Count() > 1)
        {
            return NotOnOneMachine;
        }

        return result.Segments.Count > 1 && result.Segments.Any(segment => segment.TargetKind is not (SegmentTargetKind.Meters or SegmentTargetKind.Time or SegmentTargetKind.Calories))
            ? NoTarget
            : null;
    }

    /// <summary>The workout for the Logbook, dated when it ended in the athlete's time zone; none if it does not go up.</summary>
    public static Concept2Workout? From(WorkoutResult result, WeightClass? weightClass, string timeZone)
    {
        if (WhyNot(result) is not null)
        {
            return null;
        }

        List<ResultSegment> pieces = [.. result.Segments.OrderBy(segment => segment.Position)];
        ErgMachine machine = pieces[0].Machine!.Value;
        string type = machine switch
        {
            ErgMachine.Ski => "skierg",
            ErgMachine.Bike => "bike",
            _ => "rower",
        };
        TimeZoneInfo zone = FindZone(timeZone);
        DateTimeOffset ended = pieces[^1].StartedAt + pieces[^1].Elapsed;
        string date = TimeZoneInfo.ConvertTime(ended, zone).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        List<int> rates = [.. pieces.Where(piece => piece.AverageStrokeRate > 0).Select(piece => piece.AverageStrokeRate)];
        List<int> hearts = [.. pieces.Select(piece => piece.AverageHeartRate).OfType<int>().Where(rate => rate > 0)];
        List<int> drags = [.. pieces.Select(piece => piece.DragFactor).OfType<int>().Where(drag => drag > 0)];
        int? maximumHeart = pieces.Select(piece => piece.MaximumHeartRate).OfType<int>().Where(rate => rate > 0).DefaultIfEmpty().Max() is int top and > 0 ? top : null;
        int? strokes = pieces.All(piece => piece.StrokeCount is not null) ? pieces.Sum(piece => piece.StrokeCount!.Value) : null;
        string comments = $"Splitbox · {result.Name}";

        if (pieces.Count == 1 || result.Scoring == ResultScoring.Free)
        {
            ResultSegment only = pieces[0];
            string single = result.Scoring == ResultScoring.Free || pieces.Count > 1 ? "JustRow" : only.TargetKind switch
            {
                SegmentTargetKind.Meters => "FixedDistanceSplits",
                SegmentTargetKind.Time => "FixedTimeSplits",
                SegmentTargetKind.Calories => "FixedCalorie",
                _ => "JustRow",
            };
            return new Concept2Workout(
                type, date, zone.Id, pieces.Sum(piece => piece.Meters), Tenths(pieces.Sum(piece => piece.Elapsed.Ticks)), WeightOf(machine, weightClass),
                single, Average(rates), Average(hearts), maximumHeart, strokes, pieces.Sum(piece => piece.Calories), Average(drags), null, [], comments);
        }

        List<Concept2Interval> intervals = [];
        for (int index = 0; index < pieces.Count; index++)
        {
            ResultSegment piece = pieces[index];
            TimeSpan rest = index + 1 < pieces.Count ? pieces[index + 1].StartedAt - (piece.StartedAt + piece.Elapsed) : TimeSpan.Zero;
            intervals.Add(new Concept2Interval(
                piece.TargetKind switch
                {
                    SegmentTargetKind.Time => "time",
                    SegmentTargetKind.Calories => "calorie",
                    _ => "distance",
                },
                piece.Meters,
                Tenths(piece.Elapsed.Ticks),
                piece.AverageStrokeRate > 0 ? piece.AverageStrokeRate : null,
                piece.Calories,
                piece.AverageHeartRate is > 0 ? piece.AverageHeartRate : null,
                Tenths(Math.Max(0, rest.Ticks))));
        }

        bool same = pieces.All(piece => piece.TargetKind == pieces[0].TargetKind && piece.TargetValue == pieces[0].TargetValue)
            && intervals.Take(intervals.Count - 1).Select(interval => interval.RestTime).Distinct().Count() <= 1;
        string workoutType = !same ? "VariableInterval" : pieces[0].TargetKind switch
        {
            SegmentTargetKind.Time => "FixedTimeInterval",
            SegmentTargetKind.Calories => "FixedCalorieInterval",
            _ => "FixedDistanceInterval",
        };
        return new Concept2Workout(
            type, date, zone.Id, intervals.Sum(interval => interval.Distance), intervals.Sum(interval => interval.Time), WeightOf(machine, weightClass),
            workoutType, Average(rates), Average(hearts), maximumHeart, strokes, pieces.Sum(piece => piece.Calories), Average(drags),
            intervals.Sum(interval => interval.RestTime), intervals, comments);
    }

    private static int Tenths(long ticks) => (int)Math.Round(ticks / (double)TimeSpan.TicksPerSecond * 10, MidpointRounding.AwayFromZero);

    private static int? Average(List<int> values) => values.Count == 0 ? null : (int)Math.Round(values.Average(), MidpointRounding.AwayFromZero);

    /// <summary>The Logbook asks the rower for a weight class (heavy unless the athlete said light); the others go without.</summary>
    private static string? WeightOf(ErgMachine machine, WeightClass? weightClass)
        => machine == ErgMachine.Row ? (weightClass == Athletes.WeightClass.Light ? "L" : "H") : null;

    private static TimeZoneInfo FindZone(string timeZone)
        => TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out TimeZoneInfo? zone) ? zone : TimeZoneInfo.Utc;
}

/// <summary>One interval: its kind (distance, time or calorie), the work done and the rest after it.</summary>
public sealed record Concept2Interval(string Type, int Distance, int Time, int? StrokeRate, int CaloriesTotal, int? HeartRate, int RestTime);

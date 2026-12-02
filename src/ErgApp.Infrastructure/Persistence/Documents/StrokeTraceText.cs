using ErgApp.Contracts.V1.Results;
using ErgApp.Domain.Results;

namespace ErgApp.Infrastructure.Persistence.Documents;

/// <summary>A segment's trace as text, the same packing kept on the phone and sent to the server.</summary>
internal static class StrokeTraceText
{
    public static string? Of(StrokeTrace? trace) => trace is null || trace.Points.Count == 0
        ? null
        : StrokeTraces.Encode([.. trace.Points.Select(point => new StrokeTracePoint(
            (int)Math.Round(point.At.TotalSeconds * 10), point.Meters, point.Watts, point.StrokeRate, point.HeartRate ?? 0))]);

    /// <summary>The trace back; nothing when there is none or it cannot be read (the workout is kept without it).</summary>
    public static StrokeTrace? From(string? text) => StrokeTraces.TryDecode(text, out IReadOnlyList<StrokeTracePoint> points) && points.Count > 0
        ? new StrokeTrace(points.Select(point => new TracePoint(TimeSpan.FromSeconds(point.Tenths / 10d), point.Meters, point.Watts, point.StrokeRate, point.HeartRate > 0 ? point.HeartRate : null)))
        : null;
}

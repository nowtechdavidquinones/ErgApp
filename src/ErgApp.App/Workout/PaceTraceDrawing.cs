using ErgApp.Domain.Workouts;

using Microsoft.Maui.Graphics;

namespace ErgApp.App.Workout;

/// <summary>
/// The live pace chart: the pace of the segment so far as a red line (higher is faster), the segment's average dashed
/// behind it and, when the segment has one, the target band in green. The fastest and slowest paces shown are written
/// at the left, so it reads without an axis.
/// </summary>
public sealed class PaceTraceDrawing(IReadOnlyList<PacePoint> points, TimeSpan? average = null, PaceBand? band = null) : IDrawable
{
    private static readonly Color s_red = Color.FromArgb("#E10600");
    private static readonly Color s_green = Color.FromArgb("#1DB954");
    private static readonly Color s_grey = Color.FromArgb("#8A8A92");

    public bool IsEmpty => points.Count < 2;

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        if (IsEmpty || dirtyRect.Width <= 40 || dirtyRect.Height <= 30)
        {
            return;
        }

        double fastest = points.Min(point => point.PaceSeconds);
        double slowest = points.Max(point => point.PaceSeconds);
        if (band is not null)
        {
            fastest = Math.Min(fastest, (band.Target - band.Margin).TotalSeconds);
            slowest = Math.Max(slowest, (band.Target + band.Margin).TotalSeconds);
        }

        // A little room above and below, and never a flat line for an even pace.
        double padding = Math.Max(2, (slowest - fastest) * 0.1);
        fastest -= padding;
        slowest += padding;

        float left = dirtyRect.Left + 44;
        float right = dirtyRect.Right - 4;
        float top = dirtyRect.Top + 8;
        float bottom = dirtyRect.Bottom - 8;
        double first = points[0].Seconds;
        double span = Math.Max(1, points[^1].Seconds - first);
        float X(double seconds) => left + (float)((right - left) * (seconds - first) / span);
        float Y(double pace) => top + (float)((bottom - top) * (pace - fastest) / (slowest - fastest));

        canvas.FontColor = s_grey;
        canvas.FontSize = 11;
        canvas.DrawString(WorkoutFormat.Clock(TimeSpan.FromSeconds(Math.Round(fastest + padding))), dirtyRect.Left, top - 2, 40, 14, HorizontalAlignment.Left, VerticalAlignment.Top);
        canvas.DrawString(WorkoutFormat.Clock(TimeSpan.FromSeconds(Math.Round(slowest - padding))), dirtyRect.Left, bottom - 12, 40, 14, HorizontalAlignment.Left, VerticalAlignment.Bottom);

        if (band is not null)
        {
            float bandTop = Y((band.Target - band.Margin).TotalSeconds);
            float bandBottom = Y((band.Target + band.Margin).TotalSeconds);
            canvas.FillColor = s_green.WithAlpha(0.16f);
            canvas.FillRectangle(left, bandTop, right - left, Math.Max(2, bandBottom - bandTop));
        }

        if (average is TimeSpan mean && mean > TimeSpan.Zero)
        {
            canvas.StrokeColor = s_grey.WithAlpha(0.8f);
            canvas.StrokeSize = 1.5f;
            canvas.StrokeDashPattern = [5, 4];
            float y = Y(mean.TotalSeconds);
            canvas.DrawLine(left, y, right, y);
            canvas.StrokeDashPattern = null;
        }

        PathF line = new();
        line.MoveTo(X(points[0].Seconds), Y(points[0].PaceSeconds));
        for (int index = 1; index < points.Count; index++)
        {
            line.LineTo(X(points[index].Seconds), Y(points[index].PaceSeconds));
        }

        canvas.StrokeColor = s_red;
        canvas.StrokeSize = 2.5f;
        canvas.StrokeLineJoin = LineJoin.Round;
        canvas.DrawPath(line);

        PacePoint last = points[^1];
        canvas.FillColor = s_red;
        canvas.FillCircle(X(last.Seconds), Y(last.PaceSeconds), 4);
    }
}

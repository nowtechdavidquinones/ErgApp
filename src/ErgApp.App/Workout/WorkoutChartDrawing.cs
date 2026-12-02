using System.Globalization;

using ErgApp.Application.CompletedWorkouts;

using Microsoft.Maui.Graphics;

namespace ErgApp.App.Workout;

/// <summary>
/// A finished workout's power and heart rate in time: a red bar per segment as high as its watts, grey for the
/// stations off the machines, and the heart rate as a blue line over them; the gaps are the rests. When the phone kept
/// the trace second by second, the bars fade and the watts and the pulse are drawn as continuous lines instead. Drawn
/// with Maui.Graphics, readable on the light and the dark card.
/// </summary>
public sealed class WorkoutChartDrawing(WorkoutChart chart) : IDrawable
{
    private const float LabelHeight = 16;

    private static readonly Color s_red = Color.FromArgb("#E10600");
    private static readonly Color s_blue = Color.FromArgb("#2F7DE1");
    private static readonly Color s_grey = Color.FromArgb("#8A8A92");

    /// <summary>Points averaged together so a line shows the effort, not every stroke.</summary>
    private const int Smoothing = 5;

    /// <summary>A longer silence between two moments is a rest: the line breaks there.</summary>
    private static readonly TimeSpan s_rest = TimeSpan.FromSeconds(4);

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        if (!chart.HasData || dirtyRect.Width <= 0 || dirtyRect.Height <= LabelHeight * 2)
        {
            return;
        }

        float left = dirtyRect.Left;
        float top = dirtyRect.Top + LabelHeight;
        float width = dirtyRect.Width;
        float height = dirtyRect.Height - (LabelHeight * 2);
        float bottom = top + height;
        double seconds = chart.Duration.TotalSeconds;
        float X(TimeSpan at) => left + (float)(at.TotalSeconds / seconds * width);

        canvas.StrokeColor = s_grey;
        canvas.StrokeSize = 1;
        canvas.DrawLine(left, bottom, left + width, bottom);

        int maximumWatts = Math.Max(chart.MaximumWatts, 1);
        foreach (WorkoutChartBar bar in chart.Bars)
        {
            float x = X(bar.Start);
            float barWidth = Math.Max(X(bar.Start + bar.Length) - x - 1, 2);
            float barHeight = bar.Watts is int watts ? Math.Max(height * watts / maximumWatts, 2) : height * 0.12f;
            Color color = bar.IsOnMachine && bar.Watts is not null ? s_red : s_grey;
            canvas.FillColor = chart.HasLines ? color.WithAlpha(0.22f) : color;
            canvas.FillRectangle(x, bottom - barHeight, barWidth, barHeight);
        }

        int lowest = Math.Max(chart.MinimumHeartRate - 10, 0);
        int range = Math.Max(chart.MaximumHeartRate - lowest, 1);
        if (chart.HasLines)
        {
            DrawLine(canvas, chart.Samples, sample => sample.Watts > 0 ? sample.Watts : null, X, value => bottom - (float)(height * value / maximumWatts), s_red);
            DrawLine(canvas, chart.Samples, sample => sample.HeartRate, X, value => bottom - (float)(height * (value - lowest) / range), s_blue);
        }
        else
        {
            List<PointF> beats = [];
            foreach (WorkoutChartBar bar in chart.Bars.Where(bar => bar.HeartRate > 0))
            {
                float middle = X(bar.Start + (bar.Length / 2));
                beats.Add(new PointF(middle, bottom - (height * (bar.HeartRate!.Value - lowest) / range)));
            }

            canvas.StrokeColor = s_blue;
            canvas.FillColor = s_blue;
            canvas.StrokeSize = 2.5f;
            for (int index = 0; index < beats.Count; index++)
            {
                if (index > 0)
                {
                    canvas.DrawLine(beats[index - 1], beats[index]);
                }

                canvas.FillCircle(beats[index], 3.5f);
            }
        }

        canvas.Font = Microsoft.Maui.Graphics.Font.DefaultBold;
        canvas.FontSize = 12;
        if (chart.MaximumWatts > 0)
        {
            canvas.FontColor = s_red;
            canvas.DrawString($"{chart.MaximumWatts.ToString(CultureInfo.CurrentCulture)} W", left, dirtyRect.Top, width, LabelHeight, HorizontalAlignment.Left, VerticalAlignment.Top);
        }

        if (chart.MaximumHeartRate > 0)
        {
            canvas.FontColor = s_blue;
            canvas.DrawString($"♥ {chart.MaximumHeartRate.ToString(CultureInfo.CurrentCulture)}", left, dirtyRect.Top, width, LabelHeight, HorizontalAlignment.Right, VerticalAlignment.Top);
        }

        canvas.FontColor = s_grey;
        canvas.Font = Microsoft.Maui.Graphics.Font.Default;
        canvas.DrawString("0:00", left, bottom + 2, width, LabelHeight, HorizontalAlignment.Left, VerticalAlignment.Top);
        canvas.DrawString(WorkoutFormat.Time(chart.Duration), left, bottom + 2, width, LabelHeight, HorizontalAlignment.Right, VerticalAlignment.Top);
    }

    /// <summary>A smoothed line through the moments that have the value, broken at the rests.</summary>
    private static void DrawLine(ICanvas canvas, IReadOnlyList<WorkoutChartSample> samples, Func<WorkoutChartSample, int?> valueOf, Func<TimeSpan, float> x, Func<double, float> y, Color color)
    {
        List<(TimeSpan At, int Value)> points = [.. samples.Where(sample => valueOf(sample) > 0).Select(sample => (sample.At, valueOf(sample)!.Value))];
        if (points.Count < 2)
        {
            return;
        }

        PathF path = new();
        TimeSpan? previous = null;
        for (int index = 0; index < points.Count; index++)
        {
            int from = Math.Max(0, index - (Smoothing / 2));
            int to = Math.Min(points.Count - 1, index + (Smoothing / 2));
            double average = 0;
            for (int other = from; other <= to; other++)
            {
                average += points[other].Value;
            }

            average /= to - from + 1;
            PointF point = new(x(points[index].At), y(average));
            if (previous is null || points[index].At - previous > s_rest)
            {
                path.MoveTo(point);
            }
            else
            {
                path.LineTo(point);
            }

            previous = points[index].At;
        }

        canvas.StrokeColor = color;
        canvas.StrokeSize = 2;
        canvas.DrawPath(path);
    }
}

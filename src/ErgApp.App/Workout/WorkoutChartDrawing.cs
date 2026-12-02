using System.Globalization;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.CompletedWorkouts;

using Microsoft.Maui.Graphics;

namespace ErgApp.App.Workout;

/// <summary>
/// A finished workout's power and heart rate in time, on a watts axis in round figures that starts just under the
/// effort (not at zero), so the changes show. With the trace second by second, the watts and the pulse are lines and
/// the segments are light bands with their average marked; without it, a red bar per segment or split. Grey for the
/// stations off the machines, the gaps are the rests, and a dashed line is the average power. Drawn with
/// Maui.Graphics, readable on the light and the dark card.
/// </summary>
public sealed class WorkoutChartDrawing(WorkoutChart chart) : IDrawable
{
    private const float LabelHeight = 16;
    private const float AxisWidth = 34;

    private static readonly Color s_red = Color.FromArgb("#E10600");
    private static readonly Color s_blue = Color.FromArgb("#2F7DE1");
    private static readonly Color s_grey = Color.FromArgb("#8A8A92");

    /// <summary>Points averaged together so a line shows the effort, not every stroke.</summary>
    private const int Smoothing = 5;

    /// <summary>A longer silence between two moments is a rest: the line breaks there.</summary>
    private static readonly TimeSpan s_rest = TimeSpan.FromSeconds(4);

    /// <summary>Round steps for the time axis, the first that leaves at most a few marks.</summary>
    private static readonly int[] s_timeSteps = [15, 30, 60, 120, 300, 600, 900, 1800, 3600];

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        if (!chart.HasData || dirtyRect.Width <= AxisWidth * 2 || dirtyRect.Height <= LabelHeight * 3)
        {
            return;
        }

        bool hasWatts = chart.MaximumWatts > 0;
        float left = dirtyRect.Left + (hasWatts ? AxisWidth : 0);
        float top = dirtyRect.Top + LabelHeight + 4;
        float width = dirtyRect.Right - left;
        float height = dirtyRect.Bottom - LabelHeight - 2 - top;
        float bottom = top + height;
        double seconds = chart.Duration.TotalSeconds;
        float X(TimeSpan at) => left + (float)(at.TotalSeconds / seconds * width);

        ChartScale scale = chart.WattsScale;
        float Watts(double value) => bottom - (float)(height * scale.Fraction(value));
        if (hasWatts)
        {
            DrawWattsAxis(canvas, scale, dirtyRect.Left, left, width, Watts);
        }

        DrawTimeAxis(canvas, left, width, bottom, X);
        DrawBars(canvas, bottom, height, X, Watts);
        DrawHeartRate(canvas, bottom, height, X);
        if (chart.HasLines)
        {
            DrawLine(canvas, chart.Samples, sample => sample.Watts > 0 ? sample.Watts : null, X, Watts, s_red);
        }

        if (chart.AverageWatts > 0)
        {
            float y = Watts(chart.AverageWatts);
            canvas.StrokeColor = s_red;
            canvas.StrokeSize = 1.5f;
            canvas.StrokeDashPattern = [5, 4];
            canvas.DrawLine(left, y, left + width, y);
            canvas.StrokeDashPattern = [];
        }

        DrawHeadings(canvas, dirtyRect);
    }

    /// <summary>A faint line at each round figure, with the figure on the left.</summary>
    private static void DrawWattsAxis(ICanvas canvas, ChartScale scale, float edge, float left, float width, Func<double, float> y)
    {
        canvas.Font = Microsoft.Maui.Graphics.Font.Default;
        canvas.FontSize = 11;
        canvas.FontColor = s_grey;
        canvas.StrokeSize = 1;
        foreach (int tick in scale.Ticks)
        {
            float at = y(tick);
            canvas.StrokeColor = s_grey.WithAlpha(tick == scale.Low ? 0.8f : 0.25f);
            canvas.DrawLine(left, at, left + width, at);
            canvas.DrawString(tick.ToString(CultureInfo.CurrentCulture), edge, at - (LabelHeight / 2), AxisWidth - 6, LabelHeight, HorizontalAlignment.Right, VerticalAlignment.Center);
        }
    }

    /// <summary>The start, a mark every round step and the end, without the last mark crowding the end.</summary>
    private void DrawTimeAxis(ICanvas canvas, float left, float width, float bottom, Func<TimeSpan, float> x)
    {
        canvas.Font = Microsoft.Maui.Graphics.Font.Default;
        canvas.FontSize = 11;
        canvas.FontColor = s_grey;
        canvas.StrokeColor = s_grey.WithAlpha(0.6f);
        canvas.StrokeSize = 1;
        int step = s_timeSteps.FirstOrDefault(step => chart.Duration.TotalSeconds / step <= 4, s_timeSteps[^1]);
        const float Label = 44;
        for (int second = 0; second < chart.Duration.TotalSeconds; second += step)
        {
            float at = x(TimeSpan.FromSeconds(second));
            if (second > 0 && left + width - at < Label * 1.25f)
            {
                break;
            }

            canvas.DrawLine(at, bottom, at, bottom + 3);
            canvas.DrawString(WorkoutFormat.Clock(TimeSpan.FromSeconds(second)), at - (second == 0 ? 0 : Label / 2), bottom + 3, Label, LabelHeight, second == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Center, VerticalAlignment.Top);
        }

        canvas.DrawString(WorkoutFormat.Clock(chart.Duration), left, bottom + 3, width, LabelHeight, HorizontalAlignment.Right, VerticalAlignment.Top);
    }

    /// <summary>
    /// Without the trace, a bar per segment as high as its watts. With it, the line says that: the segments are light
    /// bands, each with its average as a short mark. Off the machines, a low grey bar.
    /// </summary>
    private void DrawBars(ICanvas canvas, float bottom, float height, Func<TimeSpan, float> x, Func<double, float> y)
    {
        foreach (WorkoutChartBar bar in chart.Bars)
        {
            float from = x(bar.Start);
            float barWidth = Math.Max(x(bar.Start + bar.Length) - from - 1, 2);
            if (bar.Watts is not int watts || !bar.IsOnMachine)
            {
                canvas.FillColor = s_grey.WithAlpha(chart.HasLines ? 0.25f : 0.6f);
                canvas.FillRectangle(from, bottom - (height * 0.08f), barWidth, height * 0.08f);
                continue;
            }

            float at = y(watts);
            if (chart.HasLines)
            {
                canvas.FillColor = s_red.WithAlpha(0.07f);
                canvas.FillRectangle(from, bottom - height, barWidth, height);
                canvas.StrokeColor = s_red.WithAlpha(0.45f);
                canvas.StrokeSize = 3;
                canvas.DrawLine(from, at, from + barWidth, at);
            }
            else
            {
                canvas.FillColor = s_red;
                canvas.FillRectangle(from, at, barWidth, Math.Max(bottom - at, 2));
            }
        }
    }

    /// <summary>The pulse on its own scale, from a little under the lowest to the highest: a line, or a point per segment.</summary>
    private void DrawHeartRate(ICanvas canvas, float bottom, float height, Func<TimeSpan, float> x)
    {
        if (chart.MaximumHeartRate <= 0)
        {
            return;
        }

        int lowest = Math.Max(chart.MinimumHeartRate - 10, 0);
        int range = Math.Max(chart.MaximumHeartRate - lowest, 1);
        float Y(double beats) => bottom - (float)(height * (beats - lowest) / range);
        if (chart.HasLines)
        {
            DrawLine(canvas, chart.Samples, sample => sample.HeartRate, x, Y, s_blue);
            return;
        }

        List<PointF> beats = [.. chart.Bars.Where(bar => bar.HeartRate > 0).Select(bar => new PointF(x(bar.Start + (bar.Length / 2)), Y(bar.HeartRate!.Value)))];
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

    /// <summary>Over the chart: the highest and the average power on the left, the highest pulse on the right.</summary>
    private void DrawHeadings(ICanvas canvas, RectF area)
    {
        canvas.Font = Microsoft.Maui.Graphics.Font.DefaultBold;
        canvas.FontSize = 12;
        if (chart.MaximumWatts > 0)
        {
            string power = Localized.Format(AppResources.ChartWatts, chart.MaximumWatts, chart.AverageWatts);
            canvas.FontColor = s_red;
            canvas.DrawString(power, area.Left, area.Top, area.Width, LabelHeight, HorizontalAlignment.Left, VerticalAlignment.Top);
        }

        if (chart.MaximumHeartRate > 0)
        {
            canvas.FontColor = s_blue;
            canvas.DrawString($"♥ {chart.MaximumHeartRate.ToString(CultureInfo.CurrentCulture)}", area.Left, area.Top, area.Width, LabelHeight, HorizontalAlignment.Right, VerticalAlignment.Top);
        }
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

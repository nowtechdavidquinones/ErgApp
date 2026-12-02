using System.Globalization;

using ErgApp.Application.CompletedWorkouts;

using Microsoft.Maui.Graphics;

namespace ErgApp.App.Workout;

/// <summary>
/// A finished workout's power and heart rate in time: a red bar per segment as high as its watts, grey for the
/// stations off the machines, and the heart rate as a blue line over them; the gaps are the rests. Drawn with
/// Maui.Graphics, readable on the light and the dark card.
/// </summary>
public sealed class WorkoutChartDrawing(WorkoutChart chart) : IDrawable
{
    private const float LabelHeight = 16;

    private static readonly Color s_red = Color.FromArgb("#E10600");
    private static readonly Color s_blue = Color.FromArgb("#2F7DE1");
    private static readonly Color s_grey = Color.FromArgb("#8A8A92");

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
            canvas.FillColor = bar.IsOnMachine && bar.Watts is not null ? s_red : s_grey;
            canvas.FillRectangle(x, bottom - barHeight, barWidth, barHeight);
        }

        List<PointF> beats = [];
        int lowest = Math.Max(chart.MinimumHeartRate - 10, 0);
        int range = Math.Max(chart.MaximumHeartRate - lowest, 1);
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
}

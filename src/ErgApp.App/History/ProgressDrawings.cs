using Microsoft.Maui.Graphics;

namespace ErgApp.App.History;

/// <summary>
/// Metres week by week as bars, the current week in red and the others grey, with a date under some of them. The
/// figures above say how much: this only shows the trend.
/// </summary>
public sealed class WeeklyBarsDrawing(IReadOnlyList<int> meters, IReadOnlyList<string> labels) : IDrawable
{
    private static readonly Color s_red = Color.FromArgb("#E10600");
    private static readonly Color s_grey = Color.FromArgb("#8A8A92");

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        if (meters.Count == 0 || dirtyRect.Width < 20 || dirtyRect.Height < 40)
        {
            return;
        }

        const float labelHeight = 18;
        float top = dirtyRect.Top + 4;
        float bottom = dirtyRect.Bottom - labelHeight;
        float slot = dirtyRect.Width / meters.Count;
        float bar = Math.Max(4, slot * 0.62f);
        int highest = Math.Max(1, meters.Max());
        canvas.FontSize = 11;
        canvas.FontColor = s_grey;
        canvas.StrokeColor = s_grey.WithAlpha(0.35f);
        canvas.StrokeSize = 1;
        canvas.DrawLine(dirtyRect.Left, bottom, dirtyRect.Right, bottom);
        for (int index = 0; index < meters.Count; index++)
        {
            float x = dirtyRect.Left + (slot * index) + ((slot - bar) / 2);
            float height = (bottom - top) * meters[index] / highest;
            canvas.FillColor = index == meters.Count - 1 ? s_red : s_grey.WithAlpha(0.55f);
            if (meters[index] > 0)
            {
                canvas.FillRoundedRectangle(x, bottom - Math.Max(2, height), bar, Math.Max(2, height), 3);
            }

            if (index < labels.Count && labels[index].Length > 0)
            {
                canvas.DrawString(labels[index], dirtyRect.Left + (slot * index) - 10, bottom + 2, slot + 20, labelHeight - 2, HorizontalAlignment.Center, VerticalAlignment.Top);
            }
        }
    }
}

/// <summary>
/// Every attempt at a test as a dot on a line, oldest on the left, better higher up (a shorter time, or more metres),
/// the best in red.
/// </summary>
public sealed class TrendDrawing(IReadOnlyList<double> values, bool lowerIsBetter) : IDrawable
{
    private static readonly Color s_red = Color.FromArgb("#E10600");
    private static readonly Color s_grey = Color.FromArgb("#8A8A92");

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        if (values.Count < 2 || dirtyRect.Width < 20 || dirtyRect.Height < 20)
        {
            return;
        }

        double best = lowerIsBetter ? values.Min() : values.Max();
        double worst = lowerIsBetter ? values.Max() : values.Min();
        double spread = Math.Abs(best - worst);
        float left = dirtyRect.Left + 6;
        float width = dirtyRect.Width - 12;
        float top = dirtyRect.Top + 6;
        float bottom = dirtyRect.Bottom - 6;
        PointF At(int index)
        {
            double share = spread <= 0 ? 0.5 : Math.Abs(values[index] - worst) / spread;
            return new PointF(left + (width * index / (values.Count - 1)), bottom - (float)((bottom - top) * share));
        }

        canvas.StrokeColor = s_grey;
        canvas.StrokeSize = 2;
        PathF path = new();
        path.MoveTo(At(0));
        for (int index = 1; index < values.Count; index++)
        {
            path.LineTo(At(index));
        }

        canvas.DrawPath(path);
        for (int index = 0; index < values.Count; index++)
        {
            bool isBest = values[index] == best;
            canvas.FillColor = isBest ? s_red : s_grey;
            PointF point = At(index);
            canvas.FillCircle(point.X, point.Y, isBest ? 5 : 3.5f);
        }
    }
}

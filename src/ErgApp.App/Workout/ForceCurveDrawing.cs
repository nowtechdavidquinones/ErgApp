using Microsoft.Maui.Graphics;

namespace ErgApp.App.Workout;

/// <summary>
/// The shape of a pull: the force along the drive, from the catch to the finish, as a filled red curve on a baseline,
/// and, when given, another one faint behind it to compare with (the last stroke over the segment's average). Only the
/// shape: the figures beside it say how hard it pulled.
/// </summary>
public sealed class ForceCurveDrawing(IReadOnlyList<double> curve, IReadOnlyList<double>? behind = null) : IDrawable
{
    private static readonly Color s_red = Color.FromArgb("#E10600");
    private static readonly Color s_grey = Color.FromArgb("#8A8A92");

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        if (curve.Count < 2 || dirtyRect.Width <= 8 || dirtyRect.Height <= 8)
        {
            return;
        }

        float left = dirtyRect.Left + 2;
        float width = dirtyRect.Width - 4;
        float top = dirtyRect.Top + 4;
        float bottom = dirtyRect.Bottom - 2;
        float Y(double share) => bottom - (float)((bottom - top) * Math.Clamp(share, 0, 1));
        PathF Line(IReadOnlyList<double> points)
        {
            PathF path = new();
            for (int index = 0; index < points.Count; index++)
            {
                float x = left + (width * index / (points.Count - 1));
                if (index == 0)
                {
                    path.MoveTo(x, Y(points[index]));
                }
                else
                {
                    path.LineTo(x, Y(points[index]));
                }
            }

            return path;
        }

        if (behind is { Count: > 1 })
        {
            canvas.StrokeColor = s_grey.WithAlpha(0.7f);
            canvas.StrokeSize = 2;
            canvas.StrokeDashPattern = [4, 4];
            canvas.DrawPath(Line(behind));
            canvas.StrokeDashPattern = null;
        }

        PathF line = Line(curve);
        PathF area = new(line);
        area.LineTo(left + width, bottom);
        area.LineTo(left, bottom);
        area.Close();
        canvas.FillColor = s_red.WithAlpha(0.18f);
        canvas.FillPath(area);

        canvas.StrokeColor = s_grey.WithAlpha(0.5f);
        canvas.StrokeSize = 1;
        canvas.DrawLine(left, bottom, left + width, bottom);

        canvas.StrokeColor = s_red;
        canvas.StrokeSize = 2.5f;
        canvas.StrokeLineJoin = LineJoin.Round;
        canvas.DrawPath(line);
    }
}

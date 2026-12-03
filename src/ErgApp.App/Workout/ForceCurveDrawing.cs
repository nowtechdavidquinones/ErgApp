using Microsoft.Maui.Graphics;

namespace ErgApp.App.Workout;

/// <summary>
/// The average shape of a segment's pull: the force along the drive, from the catch to the finish, as a filled red
/// curve on a baseline. Only the shape: the figures beside it say how hard it pulled.
/// </summary>
public sealed class ForceCurveDrawing(IReadOnlyList<double> curve) : IDrawable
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
        float X(int index) => left + (width * index / (curve.Count - 1));
        float Y(double share) => bottom - (float)((bottom - top) * Math.Clamp(share, 0, 1));

        PathF line = new();
        line.MoveTo(X(0), Y(curve[0]));
        for (int index = 1; index < curve.Count; index++)
        {
            line.LineTo(X(index), Y(curve[index]));
        }

        PathF area = new(line);
        area.LineTo(X(curve.Count - 1), bottom);
        area.LineTo(X(0), bottom);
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

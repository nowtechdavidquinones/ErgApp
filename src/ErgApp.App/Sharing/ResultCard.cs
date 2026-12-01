using Microsoft.Maui.Graphics;

namespace ErgApp.App.Sharing;

/// <summary>What a shared result shows: what it was, the score, the detail, by machine, and when.</summary>
public sealed record ResultCardContent(string Kicker, string Title, string Headline, string Detail, IReadOnlyList<string> Lines, string Footer)
{
    /// <summary>The same, as plain text for where an image does not go.</summary>
    public string AsText() => string.Join("\n", new[] { $"{Title} · {Headline}", Detail }.Concat(Lines).Append(Footer).Where(line => line.Length > 0));
}

/// <summary>
/// The image a result is shared as: a portrait card (Instagram's 4:5) in the app's colours, near-black with the
/// Thre3ways red, the score large. Drawn with Maui.Graphics so the same code serves every platform.
/// </summary>
public sealed class ResultCard(ResultCardContent content) : IDrawable
{
    public const int Width = 1080;
    public const int Height = 1350;
    private const float Margin = 84;

    private static readonly Color s_ground = Color.FromArgb("#0B0B0C");
    private static readonly Color s_red = Color.FromArgb("#E10600");
    private static readonly Color s_soft = Color.FromArgb("#A3A3AB");
    private static readonly Color s_line = Color.FromArgb("#2A2A2E");

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        float width = dirtyRect.Width;
        float inner = width - (2 * Margin);
        canvas.FillColor = s_ground;
        canvas.FillRectangle(dirtyRect);

        // The red band on the left edge, like the cards on the box's whiteboard.
        canvas.FillColor = s_red;
        canvas.FillRectangle(0, 0, 18, dirtyRect.Height);

        canvas.Font = Microsoft.Maui.Graphics.Font.DefaultBold;
        canvas.FontColor = s_red;
        canvas.FontSize = 40;
        canvas.DrawString(content.Kicker.ToUpperInvariant(), Margin, Margin, inner, 60, HorizontalAlignment.Left, VerticalAlignment.Top);

        canvas.FontColor = Colors.White;
        canvas.FontSize = 64;
        canvas.DrawString(content.Title, Margin, Margin + 70, inner, 170, HorizontalAlignment.Left, VerticalAlignment.Top, TextFlow.ClipBounds);

        canvas.FontSize = content.Headline.Length > 9 ? 120 : 200;
        canvas.DrawString(content.Headline, Margin, 330, inner, 240, HorizontalAlignment.Left, VerticalAlignment.Center, TextFlow.ClipBounds);

        canvas.Font = Microsoft.Maui.Graphics.Font.Default;
        canvas.FontColor = s_soft;
        canvas.FontSize = 40;
        canvas.DrawString(content.Detail, Margin, 590, inner, 120, HorizontalAlignment.Left, VerticalAlignment.Top, TextFlow.ClipBounds);

        float y = 740;
        canvas.StrokeColor = s_line;
        canvas.StrokeSize = 3;
        foreach (string line in content.Lines.Take(5))
        {
            canvas.DrawLine(Margin, y, width - Margin, y);
            canvas.FontColor = Colors.White;
            canvas.FontSize = 38;
            canvas.DrawString(line, Margin, y + 18, inner, 60, HorizontalAlignment.Left, VerticalAlignment.Top, TextFlow.ClipBounds);
            y += 92;
        }

        canvas.Font = Microsoft.Maui.Graphics.Font.DefaultBold;
        canvas.FontColor = s_soft;
        canvas.FontSize = 34;
        canvas.DrawString(content.Footer, Margin, dirtyRect.Height - Margin - 50, inner, 50, HorizontalAlignment.Left, VerticalAlignment.Bottom);
        canvas.FontColor = s_red;
        canvas.DrawString("THRE3WAYS", Margin, dirtyRect.Height - Margin - 50, inner, 50, HorizontalAlignment.Right, VerticalAlignment.Bottom);
    }
}

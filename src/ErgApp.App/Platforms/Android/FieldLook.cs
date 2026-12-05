using Android.Content.Res;
using Android.Graphics.Drawables;

using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;

using AView = Android.Views.View;

namespace ErgApp.App.Platforms.Android;

/// <summary>
/// One look for every text field and picker: a rounded box of the field colour, with room inside and a red edge
/// while it has the focus, instead of Android's bare underline (which vanished on the cards and looked unfinished).
/// </summary>
internal static class FieldLook
{
    private const float CornerDp = 10;
    private const int HorizontalDp = 14;
    private const int VerticalDp = 10;
    private const int FocusEdgeDp = 2;

    public static void Register()
    {
        EntryHandler.Mapper.AppendToMapping(nameof(IView.Background), (handler, entry) => Apply(handler.PlatformView, entry));
        PickerHandler.Mapper.AppendToMapping(nameof(IView.Background), (handler, picker) => Apply(handler.PlatformView, picker));
        EditorHandler.Mapper.AppendToMapping(nameof(IView.Background), (handler, editor) => Apply(handler.PlatformView, editor));
    }

    private static void Apply(AView field, IView view)
    {
        Color fill = (view as VisualElement)?.BackgroundColor ?? Colors.Transparent;
        float density = field.Resources?.DisplayMetrics?.Density ?? 1;
        StateListDrawable states = new();
        states.AddState([global::Android.Resource.Attribute.StateFocused], Box(fill, density, (Color)App.Current!.Resources["BrandRed"]));
        states.AddState([], Box(fill, density, null));
        field.Background = states;
        field.BackgroundTintList = null;
        int horizontal = (int)(HorizontalDp * density);
        int vertical = (int)(VerticalDp * density);
        field.SetPadding(horizontal, vertical, horizontal, vertical);
    }

    private static GradientDrawable Box(Color fill, float density, Color? edge)
    {
        GradientDrawable box = new();
        box.SetCornerRadius(CornerDp * density);
        box.SetColor(fill.ToPlatform());
        if (edge is not null)
        {
            box.SetStroke((int)(FocusEdgeDp * density), edge.ToPlatform());
        }

        return box;
    }
}

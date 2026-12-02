using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Platform.Compatibility;

namespace ErgApp.App.Platforms.Android;

/// <summary>
/// The bottom tabs as on iPhone: tapping the tab you are in goes back to its first screen (from the day's WOD to Home,
/// from a comparison to History) instead of doing nothing.
/// </summary>
internal sealed class TabReselectShellRenderer : ShellRenderer
{
    protected override IShellItemRenderer CreateShellItemRenderer(ShellItem shellItem) => new PopToRootItemRenderer(this);

    private sealed class PopToRootItemRenderer(IShellContext context) : ShellItemRenderer(context)
    {
        protected override void OnTabReselected(ShellSection shellSection)
        {
            ArgumentNullException.ThrowIfNull(shellSection);
            if (shellSection.Navigation.NavigationStack.Count > 1)
            {
                _ = shellSection.Navigation.PopToRootAsync();
            }
        }
    }
}

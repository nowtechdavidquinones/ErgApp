namespace ErgApp.App.Navigation;

public sealed class ShellNavigator : INavigator
{
    private const string TabRoutePrefix = "//";

    public async Task GoToAsync(string route)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(route);
        if (Shell.Current is not Shell shell)
        {
            return;
        }

        if (route.StartsWith(TabRoutePrefix, StringComparison.Ordinal) && shell.Navigation.NavigationStack.Count > 1)
        {
            await shell.Navigation.PopToRootAsync(animated: false);
        }

        await shell.GoToAsync(route);
    }
}

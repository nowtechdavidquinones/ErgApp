namespace ErgApp.App.Navigation;

public sealed class ShellNavigator : INavigator
{
    public Task GoToAsync(string route)
    {
        return Shell.Current is Shell shell ? shell.GoToAsync(route) : Task.CompletedTask;
    }
}

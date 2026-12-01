namespace ErgApp.App.Navigation;

/// <summary>Asking the person to confirm something that cannot be undone.</summary>
public interface IDialogs
{
    Task<bool> ConfirmAsync(string title, string message, string accept, string cancel);
}

public sealed class ShellDialogs : IDialogs
{
    public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel)
        => Shell.Current is Shell shell ? shell.DisplayAlert(title, message, accept, cancel) : Task.FromResult(false);
}

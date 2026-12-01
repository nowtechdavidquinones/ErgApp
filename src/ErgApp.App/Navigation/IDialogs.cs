namespace ErgApp.App.Navigation;

/// <summary>Asking the person to confirm something that cannot be undone.</summary>
public interface IDialogs
{
    Task<bool> ConfirmAsync(string title, string message, string accept, string cancel);

    /// <summary>A short text the person types in (a code, a name); empty when they cancel.</summary>
    Task<string?> PromptAsync(string title, string message, string accept, string cancel, int maxLength);

    Task AlertAsync(string title, string message, string close);
}

public sealed class ShellDialogs : IDialogs
{
    public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel)
        => Shell.Current is Shell shell ? shell.DisplayAlert(title, message, accept, cancel) : Task.FromResult(false);

    public Task<string?> PromptAsync(string title, string message, string accept, string cancel, int maxLength)
        => Shell.Current is Shell shell ? shell.DisplayPromptAsync(title, message, accept, cancel, maxLength: maxLength, keyboard: Keyboard.Text) : Task.FromResult<string?>(null);

    public Task AlertAsync(string title, string message, string close)
        => Shell.Current is Shell shell ? shell.DisplayAlert(title, message, close) : Task.CompletedTask;
}

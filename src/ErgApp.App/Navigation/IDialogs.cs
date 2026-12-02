namespace ErgApp.App.Navigation;

/// <summary>Asking the person to confirm something that cannot be undone.</summary>
public interface IDialogs
{
    Task<bool> ConfirmAsync(string title, string message, string accept, string cancel);

    /// <summary>A short text the person types in (a code, a name), starting from <paramref name="initialValue"/>; null when they cancel.</summary>
    Task<string?> PromptAsync(string title, string message, string accept, string cancel, int maxLength, string initialValue = "");

    /// <summary>A whole number the person types in on the number pad; null when they cancel or type something else. Safe from any thread.</summary>
    Task<int?> AskNumberAsync(string title, string message, string accept, string cancel, int maxDigits);

    Task AlertAsync(string title, string message, string close);

    /// <summary>One of a few choices; null when the person cancels.</summary>
    Task<string?> ChooseAsync(string title, string cancel, IReadOnlyList<string> choices);
}

public sealed class ShellDialogs : IDialogs
{
    public Task<bool> ConfirmAsync(string title, string message, string accept, string cancel)
        => Shell.Current is Shell shell ? shell.DisplayAlert(title, message, accept, cancel) : Task.FromResult(false);

    public Task<string?> PromptAsync(string title, string message, string accept, string cancel, int maxLength, string initialValue = "")
        => Shell.Current is Shell shell ? shell.DisplayPromptAsync(title, message, accept, cancel, maxLength: maxLength, keyboard: Keyboard.Text, initialValue: initialValue) : Task.FromResult<string?>(null);

    public Task<int?> AskNumberAsync(string title, string message, string accept, string cancel, int maxDigits)
        => MainThread.InvokeOnMainThreadAsync(async () =>
        {
            if (Shell.Current is not Shell shell)
            {
                return null;
            }

            string? typed = await shell.DisplayPromptAsync(title, message, accept, cancel, maxLength: maxDigits, keyboard: Keyboard.Numeric);
            return int.TryParse(typed, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int number) ? number : (int?)null;
        });

    public Task AlertAsync(string title, string message, string close)
        => Shell.Current is Shell shell ? shell.DisplayAlert(title, message, close) : Task.CompletedTask;

    public async Task<string?> ChooseAsync(string title, string cancel, IReadOnlyList<string> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        if (Shell.Current is not Shell shell)
        {
            return null;
        }

        string? chosen = await shell.DisplayActionSheet(title, cancel, null, [.. choices]);
        return chosen is null || chosen == cancel ? null : chosen;
    }
}

using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Admin;
using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Account;

/// <summary>
/// The account's security and data: a new password (which ends every other session), the devices with a session
/// (close one, or all with the password), a copy of everything the server keeps (to save or send), and forgetting the
/// account for good. The phone's workouts stay.
/// </summary>
public sealed partial class AccountSecurityViewModel : ObservableObject
{
    private readonly AccountData _data;
    private readonly IDialogs _dialogs;
    private readonly IShare _share;
    private readonly IFileSystem _fileSystem;
    private readonly INavigator _navigator;
    private readonly CloudConnection _connection;

    public AccountSecurityViewModel(AccountData data, CloudConnection connection, IDialogs dialogs, IShare share, IFileSystem fileSystem, INavigator navigator)
    {
        _data = data;
        _connection = connection;
        _dialogs = dialogs;
        _share = share;
        _fileSystem = fileSystem;
        _navigator = navigator;
        Password = Status = string.Empty;
    }

    public ObservableCollection<SessionRowViewModel> Sessions { get; } = [];

    /// <summary>Asked to close every session or to forget the account.</summary>
    [ObservableProperty]
    public partial string Password { get; set; }

    [ObservableProperty]
    public partial string Status { get; private set; }

    [ObservableProperty]
    public partial string CurrentPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RepeatPassword { get; set; } = string.Empty;

    /// <summary>
    /// A new password, with the current one: the server ends every session and gives this phone a fresh one, so the
    /// other phones have to sign in again with it. The account's email is told.
    /// </summary>
    [RelayCommand]
    private async Task ChangePasswordAsync(CancellationToken cancellationToken)
    {
        if (CurrentPassword.Length == 0 || NewPassword.Length == 0)
        {
            Status = AppResources.AccountProblemMissing;
            return;
        }

        if (NewPassword != RepeatPassword)
        {
            Status = AppResources.AccountProblemRepeat;
            return;
        }

        CloudOutcome outcome = await _connection.ChangePasswordAsync(CurrentPassword, NewPassword, cancellationToken);
        if (!outcome.Succeeded)
        {
            Status = AccountProblems.Describe(outcome.Problem);
            return;
        }

        CurrentPassword = NewPassword = RepeatPassword = string.Empty;
        await LoadCommand.ExecuteAsync(null);
        Status = AppResources.SecurityPasswordChanged;
    }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        CloudReply<IReadOnlyList<CloudSessionInfo>> sessions = await _data.SessionsAsync(cancellationToken);
        Sessions.Clear();
        foreach (CloudSessionInfo session in (sessions.Value ?? []).OrderByDescending(session => session.IsCurrent).ThenByDescending(session => session.LastUsedAt))
        {
            Sessions.Add(new SessionRowViewModel(session, CloseAsync));
        }

        Status = sessions.Succeeded ? string.Empty : AdminText.Of(sessions);
    }

    [RelayCommand]
    private async Task CloseAllAsync(CancellationToken cancellationToken)
    {
        if (Password.Length == 0)
        {
            Status = AppResources.SecurityNeedPassword;
            return;
        }

        if (!await _dialogs.ConfirmAsync(AppResources.SecurityCloseAll, AppResources.SecurityCloseAllQuestion, AppResources.SecurityCloseAll, AppResources.Cancel))
        {
            return;
        }

        CloudReply<bool> done = await _data.RevokeAllSessionsAsync(Password, cancellationToken);
        Password = string.Empty;
        if (done.Succeeded)
        {
            await _navigator.GoToAsync("..");
            return;
        }

        Status = Problem(done);
    }

    [RelayCommand]
    private async Task ExportAsync(CancellationToken cancellationToken)
    {
        Status = AppResources.AccountBusy;
        CloudReply<string> export = await _data.ExportAsync(cancellationToken);
        if (export.Value is not { } json)
        {
            Status = AdminText.Of(export);
            return;
        }

        string path = Path.Combine(_fileSystem.CacheDirectory, $"splitbox-mis-datos-{DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.json");
        await File.WriteAllTextAsync(path, json, cancellationToken);
        Status = string.Empty;
        await _share.RequestAsync(new ShareFileRequest { Title = AppResources.SecurityExport, File = new ShareFile(path, "application/json") });
    }

    [RelayCommand]
    private async Task DeleteAccountAsync(CancellationToken cancellationToken)
    {
        if (Password.Length == 0)
        {
            Status = AppResources.SecurityNeedPassword;
            return;
        }

        if (!await _dialogs.ConfirmAsync(AppResources.SecurityDelete, AppResources.SecurityDeleteQuestion, AppResources.SecurityDeleteConfirm, AppResources.Cancel))
        {
            return;
        }

        CloudReply<bool> done = await _data.DeleteAccountAsync(Password, cancellationToken);
        Password = string.Empty;
        if (done.Succeeded)
        {
            await _dialogs.AlertAsync(AppResources.SecurityDelete, AppResources.SecurityDeleted, AppResources.Close);
            await _navigator.GoToAsync("..");
            return;
        }

        Status = Problem(done);
    }

    private async Task CloseAsync(SessionRowViewModel session)
    {
        CloudReply<bool> done = await _data.RevokeSessionAsync(session.Id, CancellationToken.None);
        if (done.Succeeded)
        {
            Sessions.Remove(session);
            return;
        }

        Status = AdminText.Of(done);
    }

    private static string Problem(CloudReply<bool> reply) => reply.Code switch
    {
        "invalid_credentials" => AppResources.SecurityWrongPassword,
        "last_manager" => AppResources.SecurityLastManager,
        "last_platform_admin" => AppResources.PlatformLastAdmin,
        _ => AdminText.Of(reply),
    };
}

public sealed partial class SessionRowViewModel(CloudSessionInfo session, Func<SessionRowViewModel, Task> close)
{
    public Guid Id { get; } = session.Id;

    public string Device { get; } = session.IsCurrent ? $"{session.Device} ({AppResources.SecurityThisPhone})" : session.Device;

    public string WhenText { get; } = Localized.Format(AppResources.SecurityLastUsed, session.LastUsedAt.ToLocalTime().ToString("d MMM HH:mm", CultureInfo.CurrentCulture));

    public bool CanClose { get; } = !session.IsCurrent;

    [RelayCommand]
    private Task CloseAsync() => close(this);
}

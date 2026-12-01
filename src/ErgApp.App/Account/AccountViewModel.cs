using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Account;

/// <summary>
/// The athlete's Thre3ways account: sign in to the box's server, change the temporary password, see who they are
/// and in which boxes, or sign out. Nothing here is needed to train; it only adds the box.
/// </summary>
public sealed partial class AccountViewModel : ObservableObject
{
    private readonly CloudConnection _connection;
    private readonly ResultUploadTrigger _uploads;
    private string? _temporaryPassword;

    public AccountViewModel(CloudConnection connection, ResultUploadTrigger uploads)
    {
        _connection = connection;
        _uploads = uploads;
        UploadsText = string.Empty;
        ServerText = string.Empty;
        Email = string.Empty;
        Password = string.Empty;
        CurrentPassword = string.Empty;
        NewPassword = string.Empty;
        RepeatPassword = string.Empty;
        DisplayName = string.Empty;
        AccountEmail = string.Empty;
        ServerName = string.Empty;
        Problem = string.Empty;
        Notice = string.Empty;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChangingPassword), nameof(IsSignedIn))]
    public partial bool IsSignedOut { get; private set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSignedIn))]
    public partial bool IsChangingPassword { get; private set; }

    public bool IsSignedIn => !IsSignedOut && !IsChangingPassword;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand), nameof(ChangePasswordCommand), nameof(SignOutCommand), nameof(RefreshCommand), nameof(SendResultsCommand))]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    public partial string ServerText { get; set; }

    [ObservableProperty]
    public partial string Email { get; set; }

    [ObservableProperty]
    public partial string Password { get; set; }

    /// <summary>Only asked when the app no longer remembers the temporary password (it was closed in between).</summary>
    [ObservableProperty]
    public partial bool AsksCurrentPassword { get; private set; }

    [ObservableProperty]
    public partial string CurrentPassword { get; set; }

    [ObservableProperty]
    public partial string NewPassword { get; set; }

    [ObservableProperty]
    public partial string RepeatPassword { get; set; }

    [ObservableProperty]
    public partial string DisplayName { get; private set; }

    [ObservableProperty]
    public partial string AccountEmail { get; private set; }

    [ObservableProperty]
    public partial string ServerName { get; private set; }

    public ObservableCollection<string> Boxes { get; } = [];

    /// <summary>How many results are up, waiting or refused.</summary>
    [ObservableProperty]
    public partial string UploadsText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    public partial string Problem { get; private set; }

    public bool HasProblem => Problem.Length > 0;

    /// <summary>Why the session ended on its own (closed on the server, account blocked), said once.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; }

    public bool HasNotice => Notice.Length > 0;

    private bool IsIdle => !IsBusy;

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        await ShowAsync(cancellationToken);
        Notice = _connection.LastEndReason switch
        {
            CloudProblem.Blocked => AppResources.AccountEndedBlocked,
            CloudProblem.SessionEnded => AppResources.AccountEndedByServer,
            _ => string.Empty,
        };
        if (_uploads.LastReport is SyncReport last)
        {
            ShowUploads(last);
        }

        if (IsSignedIn)
        {
            _uploads.Kick();

            // Quietly bring the boxes up to date; without network it keeps what it knew.
            CloudOutcome refreshed = await _connection.RefreshAccountAsync(cancellationToken);
            if (refreshed.Problem is CloudProblem.SessionEnded or CloudProblem.Blocked)
            {
                Notice = refreshed.Problem == CloudProblem.Blocked ? AppResources.AccountEndedBlocked : AppResources.AccountEndedByServer;
            }

            await ShowAsync(cancellationToken);
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SignInAsync(CancellationToken cancellationToken)
    {
        if (Email.Trim().Length == 0 || Password.Length == 0)
        {
            Problem = AppResources.AccountProblemMissing;
            return;
        }

        IsBusy = true;
        try
        {
            CloudOutcome outcome = await _connection.SignInAsync(ServerText, Email, Password, cancellationToken);
            Problem = Describe(outcome.Problem);
            if (outcome.Succeeded)
            {
                _temporaryPassword = Password;
                Password = string.Empty;
                Notice = string.Empty;
                await ShowAsync(cancellationToken);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ChangePasswordAsync(CancellationToken cancellationToken)
    {
        string current = _temporaryPassword ?? CurrentPassword;
        if (current.Length == 0 || NewPassword.Length == 0)
        {
            Problem = AppResources.AccountProblemMissing;
            return;
        }

        if (NewPassword != RepeatPassword)
        {
            Problem = AppResources.AccountProblemRepeat;
            return;
        }

        IsBusy = true;
        try
        {
            CloudOutcome outcome = await _connection.ChangePasswordAsync(current, NewPassword, cancellationToken);
            Problem = Describe(outcome.Problem);
            if (outcome.Succeeded)
            {
                _temporaryPassword = null;
                CurrentPassword = NewPassword = RepeatPassword = string.Empty;
            }

            await ShowAsync(cancellationToken);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        try
        {
            CloudOutcome outcome = await _connection.RefreshAccountAsync(cancellationToken);
            Problem = Describe(outcome.Problem);
            await ShowAsync(cancellationToken);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SendResultsAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        try
        {
            SyncReport report = await _uploads.SyncNowAsync(cancellationToken);
            ShowUploads(report);
            Problem = report.Problem is CloudProblem.None or CloudProblem.NotSignedIn ? string.Empty : Describe(report.Problem);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SignOutAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        try
        {
            await _connection.SignOutAsync(cancellationToken);
            _temporaryPassword = null;
            Problem = string.Empty;
            await ShowAsync(cancellationToken);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ShowAsync(CancellationToken cancellationToken)
    {
        CloudSession? session = await _connection.CurrentAsync(cancellationToken);
        IsSignedOut = session is null;
        IsChangingPassword = session?.MustChangePassword == true;
        AsksCurrentPassword = IsChangingPassword && _temporaryPassword is null;
        Boxes.Clear();
        if (session is null)
        {
            DisplayName = AccountEmail = string.Empty;
            return;
        }

        if (ServerText.Length == 0)
        {
            ServerText = session.Server.Host;
        }

        ServerName = session.Server.Host;
        DisplayName = session.Account?.DisplayName ?? string.Empty;
        AccountEmail = session.Account?.Email ?? string.Empty;
        foreach (CloudBox box in session.Account?.Boxes ?? [])
        {
            string role = box.CanManage ? AppResources.AccountRoleManager : box.IsCoach ? AppResources.AccountRoleCoach : AppResources.AccountRoleAthlete;
            Boxes.Add(box.IsSuspended ? Localized.Format(AppResources.AccountBoxSuspended, box.Name, role) : $"{box.Name} · {role}");
        }

        if (Boxes.Count == 0)
        {
            Boxes.Add(AppResources.AccountNoBoxes);
        }
    }

    private void ShowUploads(SyncReport report)
        => UploadsText = Localized.Format(AppResources.AccountUploads, report.Uploaded, report.Pending, report.Rejected);

    private static string Describe(CloudProblem problem) => problem switch
    {
        CloudProblem.None => string.Empty,
        CloudProblem.Unreachable => AppResources.AccountProblemUnreachable,
        CloudProblem.InvalidServer => AppResources.AccountProblemServer,
        CloudProblem.InvalidCredentials => AppResources.AccountProblemCredentials,
        CloudProblem.LockedOut => AppResources.AccountProblemLockedOut,
        CloudProblem.Blocked => AppResources.AccountEndedBlocked,
        CloudProblem.WeakPassword => AppResources.AccountProblemWeak,
        CloudProblem.SessionEnded or CloudProblem.NotSignedIn => AppResources.AccountEndedByServer,
        _ => AppResources.AccountProblemOther,
    };
}

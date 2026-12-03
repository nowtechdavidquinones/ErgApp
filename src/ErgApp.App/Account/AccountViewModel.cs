using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout.Editor;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Account;

/// <summary>
/// The athlete's Splitbox account: sign in to the box's server, change the temporary password, see who they are
/// and in which boxes, or sign out. Nothing here is needed to train; it only adds the box.
/// </summary>
public sealed partial class AccountViewModel : ObservableObject
{
    private readonly CloudConnection _connection;
    private readonly ResultUploadTrigger _uploads;
    private readonly BoxChallenges _profiles;
    private readonly INavigator _navigator;
    private readonly AccountData _data;
    private readonly IDialogs _dialogs;
    private string? _temporaryPassword;

    /// <summary>The profile's birth year is kept on the phone to estimate the maximum heart rate for the zones.</summary>
    private readonly Settings.IHeartRateSettings _heartRateSettings;

    public AccountViewModel(CloudConnection connection, ResultUploadTrigger uploads, BoxChallenges profiles, INavigator navigator, AccountData data, Settings.IHeartRateSettings heartRateSettings, IDialogs dialogs)
    {
        _dialogs = dialogs;
        _heartRateSettings = heartRateSettings;
        _data = data;
        ResetCode = string.Empty;
        _connection = connection;
        _uploads = uploads;
        _profiles = profiles;
        _navigator = navigator;
        BirthYearText = string.Empty;
        NicknameText = string.Empty;
        ProfileStatus = string.Empty;
        Sexes =
        [
            new(() => AppResources.ProfileNotSaid, 0, option => Pick(Sexes!, option)),
            new(() => AppResources.ProfileWoman, 1, option => Pick(Sexes!, option)),
            new(() => AppResources.ProfileMan, 2, option => Pick(Sexes!, option)),
        ];
        Weights =
        [
            new(() => AppResources.ProfileNotSaid, 0, option => Pick(Weights!, option)),
            new(() => AppResources.ProfileLight, 1, option => Pick(Weights!, option)),
            new(() => AppResources.ProfileHeavy, 2, option => Pick(Weights!, option)),
        ];
        Sexes[0].IsSelected = true;
        Weights[0].IsSelected = true;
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
    [NotifyCanExecuteChangedFor(nameof(SignInCommand), nameof(ChangePasswordCommand), nameof(SignOutCommand), nameof(RefreshCommand), nameof(SendResultsCommand), nameof(SaveProfileCommand), nameof(SignUpCommand), nameof(JoinBoxCommand))]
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

    /// <summary>With more than one box: which one Home, the WODs, the challenges and the results go to.</summary>
    public ObservableCollection<OptionViewModel> BoxChoices { get; } = [];

    [ObservableProperty]
    public partial bool HasBoxChoice { get; private set; }

    private readonly List<Guid> _choosableBoxes = [];

    /// <summary>Sex, birth year and weight class, for the rankings' filters (as Concept2's).</summary>
    public IReadOnlyList<Workout.Editor.OptionViewModel> Sexes { get; }

    public IReadOnlyList<Workout.Editor.OptionViewModel> Weights { get; }

    [ObservableProperty]
    public partial string BirthYearText { get; set; }

    /// <summary>What the box's screen shows instead of the athlete's name; empty for their name.</summary>
    [ObservableProperty]
    public partial string NicknameText { get; set; }

    /// <summary>The profile came from the server, so an empty nickname means taking it away, not «unknown».</summary>
    private bool _profileLoaded;

    [ObservableProperty]
    public partial string ProfileStatus { get; private set; }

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
            await LoadProfileAsync(cancellationToken);

            // Quietly bring the boxes up to date; without network it keeps what it knew.
            CloudOutcome refreshed = await _connection.RefreshAccountAsync(cancellationToken);
            if (refreshed.Problem is CloudProblem.SessionEnded or CloudProblem.Blocked)
            {
                Notice = refreshed.Problem == CloudProblem.Blocked ? AppResources.AccountEndedBlocked : AppResources.AccountEndedByServer;
            }

            await ShowAsync(cancellationToken);
        }
    }

    /// <summary>Signed out, with the code a box shared: a new account that asks to join that box.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotSigningUp))]
    public partial bool IsSigningUp { get; private set; }

    public bool IsNotSigningUp => !IsSigningUp;

    [ObservableProperty]
    public partial string JoinCodeText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SignUpName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SignUpPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SignUpRepeat { get; set; } = string.Empty;

    [RelayCommand]
    private void ShowSignUp()
    {
        IsResettingPassword = false;
        IsSigningUp = true;
        Problem = string.Empty;
    }

    [RelayCommand]
    private void CancelSignUp()
    {
        IsSigningUp = false;
        JoinCodeText = SignUpName = SignUpPassword = SignUpRepeat = string.Empty;
        Problem = string.Empty;
    }

    /// <summary>The account is made with the box's code; it is signed in at once and waits for the box's managers.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SignUpAsync(CancellationToken cancellationToken)
    {
        if (JoinCodeText.Trim().Length == 0 || SignUpName.Trim().Length == 0 || Email.Trim().Length == 0 || SignUpPassword.Length == 0)
        {
            Problem = AppResources.AccountProblemMissing;
            return;
        }

        if (SignUpPassword != SignUpRepeat)
        {
            Problem = AppResources.AccountProblemRepeat;
            return;
        }

        IsBusy = true;
        try
        {
            CloudOutcome outcome = await _connection.SignUpWithCodeAsync(ServerText, JoinCodeText, Email, SignUpName, SignUpPassword, cancellationToken);
            Problem = AccountProblems.Describe(outcome.Problem);
            if (outcome.Succeeded)
            {
                CancelSignUp();
                Notice = AppResources.AccountJoinSent;
                await ShowAsync(cancellationToken);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Signed in: asks to join another box with the code it shared.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task JoinBoxAsync(CancellationToken cancellationToken)
    {
        string? code = await _dialogs.PromptAsync(AppResources.AccountJoinTitle, AppResources.AccountJoinMessage, AppResources.AccountJoinAction, AppResources.Cancel, 12);
        if (string.IsNullOrWhiteSpace(code))
        {
            return;
        }

        IsBusy = true;
        try
        {
            CloudReply<CloudJoinedBox> joined = await _data.JoinBoxAsync(code, cancellationToken);
            Notice = joined.Value is { } box
                ? Localized.Format(box.IsPending ? AppResources.AccountJoinPending : AppResources.AccountJoinAlready, box.Name)
                : joined.Code == "not_found" ? AppResources.AccountProblemJoinCode
                : Admin.AdminText.Of(joined);
            await ShowAsync(cancellationToken);
        }
        finally
        {
            IsBusy = false;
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
            Problem = AccountProblems.Describe(outcome.Problem);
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

    /// <summary>A lost password: a code by email, then the code and a new password. Works signed out.</summary>
    [ObservableProperty]
    public partial bool IsResettingPassword { get; private set; }

    [ObservableProperty]
    public partial string ResetCode { get; set; }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SendResetCodeAsync(CancellationToken cancellationToken)
    {
        if (Email.Trim().Length == 0)
        {
            Problem = AppResources.AccountProblemMissing;
            return;
        }

        IsBusy = true;
        try
        {
            CloudOutcome outcome = await _data.RequestPasswordCodeAsync(ServerText, Email, cancellationToken);
            Problem = AccountProblems.Describe(outcome.Problem);
            if (outcome.Succeeded)
            {
                IsResettingPassword = true;
                Notice = AppResources.AccountResetCodeSent;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ResetWithCodeAsync(CancellationToken cancellationToken)
    {
        if (ResetCode.Trim().Length == 0 || NewPassword.Length == 0)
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
            CloudOutcome outcome = await _data.ResetPasswordWithCodeAsync(ServerText, Email, ResetCode, NewPassword, cancellationToken);
            Problem = AccountProblems.Describe(outcome.Problem);
            if (outcome.Succeeded)
            {
                Password = NewPassword;
                NewPassword = RepeatPassword = ResetCode = string.Empty;
                IsResettingPassword = false;
                Notice = AppResources.AccountResetDone;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void CancelReset()
    {
        IsResettingPassword = false;
        ResetCode = NewPassword = RepeatPassword = string.Empty;
    }

    [RelayCommand]
    private Task OpenSecurityAsync() => _navigator.GoToAsync(Routes.AccountSecurity);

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
            Problem = AccountProblems.Describe(outcome.Problem);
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
            Problem = AccountProblems.Describe(outcome.Problem);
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
            Problem = report.Problem is CloudProblem.None or CloudProblem.NotSignedIn ? string.Empty : AccountProblems.Describe(report.Problem);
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
        BoxChoices.Clear();
        _choosableBoxes.Clear();
        CloudBox? active = session.ActiveBox;
        foreach (CloudBox box in (session.Account?.Boxes ?? []).Where(box => box.IsActive))
        {
            int index = _choosableBoxes.Count;
            _choosableBoxes.Add(box.BoxId);
            OptionViewModel choice = new(() => box.Name, index, ChooseBox) { IsSelected = box.BoxId == active?.BoxId };
            BoxChoices.Add(choice);
        }

        HasBoxChoice = BoxChoices.Count > 1;
        foreach (CloudBox box in session.Account?.Boxes ?? [])
        {
            string role = box.CanManage ? AppResources.AccountRoleManager : box.IsCoach ? AppResources.AccountRoleCoach : AppResources.AccountRoleAthlete;
            Boxes.Add(box.IsSuspended ? Localized.Format(AppResources.AccountBoxSuspended, box.Name, role)
                : box.IsPending ? Localized.Format(AppResources.AccountBoxPending, box.Name)
                : $"{box.Name} · {role}");
        }

        if (Boxes.Count == 0)
        {
            Boxes.Add(AppResources.AccountNoBoxes);
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task SaveProfileAsync(CancellationToken cancellationToken)
    {
        int? year = null;
        if (BirthYearText.Trim().Length > 0)
        {
            if (!int.TryParse(BirthYearText.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.CurrentCulture, out int parsed))
            {
                ProfileStatus = AppResources.ProfileBadYear;
                return;
            }

            year = parsed;
        }

        int sex = Sexes.First(option => option.IsSelected).Value;
        int weight = Weights.First(option => option.IsSelected).Value;
        string nickname = NicknameText.Trim();
        CloudProfile profile = new(
            sex switch { 1 => "female", 2 => "male", _ => null },
            year,
            weight switch { 1 => "light", 2 => "heavy", _ => null },
            nickname.Length > 0 || _profileLoaded ? nickname : null);
        IsBusy = true;
        try
        {
            CloudProblem problem = await _profiles.SaveProfileAsync(profile, cancellationToken);
            if (problem == CloudProblem.None)
            {
                _heartRateSettings.BirthYear = year;
            }

            ProfileStatus = problem switch
            {
                CloudProblem.None => AppResources.ProfileSaved,
                CloudProblem.Unreachable => AppResources.AccountProblemUnreachable,
                _ => AppResources.ProfileRejected,
            };
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadProfileAsync(CancellationToken cancellationToken)
    {
        (CloudProfile? profile, _) = await _profiles.ProfileAsync(cancellationToken);
        if (profile is null)
        {
            return;
        }

        Pick(Sexes, Sexes[profile.Sex switch { "female" => 1, "male" => 2, _ => 0 }]);
        Pick(Weights, Weights[profile.WeightClass switch { "light" => 1, "heavy" => 2, _ => 0 }]);
        BirthYearText = profile.BirthYear?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? string.Empty;
        NicknameText = profile.Nickname ?? string.Empty;
        _profileLoaded = true;
        _heartRateSettings.BirthYear = profile.BirthYear;
    }

    private static void Pick(IReadOnlyList<Workout.Editor.OptionViewModel> options, Workout.Editor.OptionViewModel chosen)
    {
        foreach (Workout.Editor.OptionViewModel option in options)
        {
            option.IsSelected = ReferenceEquals(option, chosen);
        }
    }

    private void ShowUploads(SyncReport report)
        => UploadsText = Localized.Format(AppResources.AccountUploads, report.Uploaded, report.Pending, report.Rejected);

    private void ChooseBox(OptionViewModel option)
    {
        foreach (OptionViewModel other in BoxChoices)
        {
            other.IsSelected = ReferenceEquals(other, option);
        }

        _ = ChooseBoxAsync(_choosableBoxes[option.Value]);
    }

    private async Task ChooseBoxAsync(Guid boxId)
    {
        try
        {
            await _connection.ChooseBoxAsync(boxId, CancellationToken.None);
            _uploads.Kick();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Problem = AppResources.AccountProblemOther;
        }
    }
}

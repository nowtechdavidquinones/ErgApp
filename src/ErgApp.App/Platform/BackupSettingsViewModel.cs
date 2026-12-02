using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout.Editor;
using ErgApp.Application.Cloud;

using PlatformService = ErgApp.Application.Cloud.PlatformAdmin;

namespace ErgApp.App.Platform;

/// <summary>
/// Where the daily copies of the database go, for platform admins: WebDAV, S3-compatible storage or SFTP, with how many
/// days to keep. The password is typed here and goes to the server, which keeps it encrypted and never sends it back
/// (an empty field keeps the one there was). The passphrase that encrypts the copies stays in the stack.
/// </summary>
public sealed partial class BackupSettingsViewModel : ObservableObject
{
    private static readonly string[] s_destinations = ["webdav", "s3", "sftp"];

    private readonly PlatformService _platform;
    private readonly IDialogs _dialogs;

    public BackupSettingsViewModel(PlatformService platform, IDialogs dialogs)
    {
        _platform = platform;
        _dialogs = dialogs;
        Destinations =
        [
            new(() => AppResources.BackupWebDav, 0, Choose),
            new(() => AppResources.BackupS3, 1, Choose),
            new(() => AppResources.BackupSftp, 2, Choose),
        ];
        Destinations[0].IsSelected = true;
    }

    public IReadOnlyList<OptionViewModel> Destinations { get; }

    [ObservableProperty]
    public partial bool Enabled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AddressHint), nameof(UserHint), nameof(SecretHint), nameof(IsS3))]
    public partial int Destination { get; private set; }

    [ObservableProperty]
    public partial string AddressText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string UserText { get; set; } = string.Empty;

    /// <summary>Empty keeps the password the server already has.</summary>
    [ObservableProperty]
    public partial string SecretText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PathText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RegionText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string KeepDaysText { get; set; } = "30";

    [ObservableProperty]
    public partial string LastCopyText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Status { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSecret { get; private set; }

    public bool IsS3 => Destination == 1;

    public string AddressHint => Destination switch
    {
        1 => AppResources.BackupAddressS3,
        2 => AppResources.BackupAddressSftp,
        _ => AppResources.BackupAddressWebDav,
    };

    public string UserHint => Destination == 1 ? AppResources.BackupUserS3 : AppResources.BackupUser;

    public string SecretHint => (Destination == 1 ? AppResources.BackupSecretS3 : AppResources.BackupSecret) + (HasSecret ? AppResources.BackupSecretKept : string.Empty);

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        CloudReply<CloudBackupSettings> reply = await _platform.RunAsync((api, server, token, call) => api.BackupSettingsAsync(server, token, call), cancellationToken);
        if (reply.Value is not { } settings)
        {
            Status = reply.Unreachable ? AppResources.AdminOffline : Localized.Format(AppResources.AdminRejected, reply.Code);
            return;
        }

        Enabled = settings.Enabled;
        Choose(Destinations[Math.Max(0, Array.IndexOf(s_destinations, settings.Destination))]);
        AddressText = settings.Address ?? string.Empty;
        UserText = settings.User ?? string.Empty;
        PathText = settings.Path ?? string.Empty;
        RegionText = settings.Region ?? string.Empty;
        KeepDaysText = settings.KeepDays.ToString(CultureInfo.CurrentCulture);
        HasSecret = settings.HasSecret;
        SecretText = string.Empty;
        OnPropertyChanged(nameof(SecretHint));
        LastCopyText = settings.LastAttemptAt is null
            ? AppResources.BackupNeverReported
            : Localized.Format(
                AppResources.BackupLastCopy,
                settings.LastSuccessAt?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? "—",
                settings.LastMessage ?? string.Empty);
        Status = string.Empty;
    }

    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        if (!int.TryParse(KeepDaysText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int keepDays) || keepDays < 1)
        {
            Status = AppResources.BackupBadDays;
            return;
        }

        string? reason = await _dialogs.PromptAsync(AppResources.PlatformReasonTitle, AppResources.PlatformReasonMessage, AppResources.PlatformReasonGo, AppResources.Cancel, 200);
        if (string.IsNullOrWhiteSpace(reason))
        {
            Status = AppResources.PlatformReasonRequired;
            return;
        }

        CloudBackupDraft draft = new(
            Enabled,
            s_destinations[Destination],
            Blank(AddressText),
            Blank(UserText),
            SecretText.Length == 0 ? null : SecretText,
            Blank(PathText),
            IsS3 ? Blank(RegionText) : null,
            keepDays);
        CloudReply<CloudBackupSettings> saved = await _platform.RunAsync((api, server, token, call) => api.SaveBackupSettingsAsync(server, token, draft, reason.Trim(), call), cancellationToken);
        SecretText = string.Empty;
        if (saved.Succeeded)
        {
            HasSecret = saved.Value!.HasSecret;
            OnPropertyChanged(nameof(SecretHint));
            Status = AppResources.AdminSaved;
            return;
        }

        Status = saved.Code == "invalid_backup_settings"
            ? Localized.Format(AppResources.BackupInvalid, string.Join(", ", saved.Details))
            : saved.Unreachable ? AppResources.AdminOffline : Localized.Format(AppResources.AdminRejected, saved.Code);
    }

    private void Choose(OptionViewModel chosen)
    {
        foreach (OptionViewModel option in Destinations)
        {
            option.IsSelected = ReferenceEquals(option, chosen);
        }

        Destination = chosen.Value;
    }

    private static string? Blank(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

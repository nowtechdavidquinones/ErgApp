using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Admin;
using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

using PlatformService = ErgApp.Application.Cloud.PlatformAdmin;

namespace ErgApp.App.Platform;

/// <summary>
/// The platform for its admins: the boxes (create one with its manager, suspend, name a new manager to rescue one),
/// an account found by email (block, close its sessions, a temporary password) and the admins. Every action asks why:
/// the reason goes to the audit. Nothing here opens what happens inside a box.
/// </summary>
public sealed partial class PlatformViewModel : ObservableObject
{
    private readonly PlatformService _platform;
    private readonly IDialogs _dialogs;
    private readonly IClipboard _clipboard;
    private readonly INavigator _navigator;
    private Guid? _me;

    public PlatformViewModel(PlatformService platform, IDialogs dialogs, IClipboard clipboard, INavigator navigator)
    {
        _platform = platform;
        _dialogs = dialogs;
        _clipboard = clipboard;
        _navigator = navigator;
        Status = NewBoxName = NewManagerEmail = NewManagerName = SearchEmail = AccountText = PasswordFor = NewAdminEmail = string.Empty;
    }

    public ObservableCollection<PlatformBoxViewModel> Boxes { get; } = [];

    public ObservableCollection<PlatformAdminRowViewModel> Admins { get; } = [];

    [ObservableProperty]
    public partial string Status { get; private set; }

    [ObservableProperty]
    public partial string NewBoxName { get; set; }

    [ObservableProperty]
    public partial string NewManagerEmail { get; set; }

    [ObservableProperty]
    public partial string NewManagerName { get; set; }

    [ObservableProperty]
    public partial string SearchEmail { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAccount), nameof(BlockText))]
    public partial CloudPlatformAccount? Account { get; private set; }

    public bool HasAccount => Account is not null;

    public string BlockText => Account?.IsBlocked == true ? AppResources.PlatformUnblock : AppResources.PlatformBlock;

    [ObservableProperty]
    public partial string AccountText { get; private set; }

    [ObservableProperty]
    public partial string NewAdminEmail { get; set; }

    /// <summary>A temporary password just given: shown once.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPassword))]
    public partial string? Password { get; private set; }

    public bool HasPassword => Password is not null;

    [ObservableProperty]
    public partial string PasswordFor { get; private set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (!await _platform.IsPlatformAdminAsync(cancellationToken))
        {
            Status = AppResources.PlatformNotAdmin;
            return;
        }

        _me = await _platform.MeAsync(cancellationToken);
        await RefreshAsync(cancellationToken);
    }

    [RelayCommand]
    private Task BackupsAsync() => _navigator.GoToAsync(Routes.BackupSettings);

    [RelayCommand]
    private Task GlobalEventsAsync() => _navigator.GoToAsync(Routes.GlobalEvents);

    [RelayCommand]
    private async Task CreateBoxAsync(CancellationToken cancellationToken)
    {
        string? reason = await ReasonAsync();
        if (reason is null)
        {
            return;
        }

        string name = NewBoxName.Trim();
        string email = NewManagerEmail.Trim();
        string? manager = string.IsNullOrWhiteSpace(NewManagerName) ? null : NewManagerName.Trim();
        CloudReply<CloudManager> created = await _platform.RunAsync((api, server, token, call) => api.CreateBoxAsync(server, token, name, email, manager, reason, call), cancellationToken);
        if (created.Value is { } done)
        {
            NewBoxName = NewManagerEmail = NewManagerName = string.Empty;
            ShowPassword(done);
            await RefreshAsync(cancellationToken);
            return;
        }

        Status = PlatformText.Of(created);
    }

    [RelayCommand]
    private async Task FindAccountAsync(CancellationToken cancellationToken)
    {
        string email = SearchEmail.Trim();
        CloudReply<CloudPlatformAccount> found = await _platform.RunAsync((api, server, token, call) => api.FindAccountAsync(server, token, email, call), cancellationToken);
        ShowAccount(found.Value);
        Status = found.Succeeded ? string.Empty : PlatformText.Of(found);
    }

    [RelayCommand]
    private async Task ToggleBlockAsync(CancellationToken cancellationToken)
    {
        if (Account is not { } account || await ReasonAsync() is not string reason)
        {
            return;
        }

        bool block = !account.IsBlocked;
        CloudReply<bool> done = await _platform.RunAsync((api, server, token, call) => api.BlockAsync(server, token, account.Id, block, reason, call), cancellationToken);
        Status = done.Succeeded ? string.Empty : PlatformText.Of(done);
        await FindAccountAsync(cancellationToken);
    }

    [RelayCommand]
    private async Task RevokeSessionsAsync(CancellationToken cancellationToken)
    {
        if (Account is not { } account || await ReasonAsync() is not string reason)
        {
            return;
        }

        CloudReply<bool> done = await _platform.RunAsync((api, server, token, call) => api.RevokeSessionsAsync(server, token, account.Id, reason, call), cancellationToken);
        Status = done.Succeeded ? AppResources.PlatformSessionsClosed : PlatformText.Of(done);
    }

    [RelayCommand]
    private async Task ResetPasswordAsync(CancellationToken cancellationToken)
    {
        if (Account is not { } account || await ReasonAsync() is not string reason)
        {
            return;
        }

        CloudReply<string> reset = await _platform.RunAsync((api, server, token, call) => api.ResetPasswordAsync(server, token, account.Id, reason, call), cancellationToken);
        if (reset.Value is { } password)
        {
            ShowPassword(new CloudManager(account.Email, password));
            Status = string.Empty;
            return;
        }

        Status = PlatformText.Of(reset);
    }

    [RelayCommand]
    private async Task GrantAdminAsync(CancellationToken cancellationToken)
    {
        if (await ReasonAsync() is not string reason)
        {
            return;
        }

        string email = NewAdminEmail.Trim();
        CloudReply<bool> done = await _platform.RunAsync((api, server, token, call) => api.GrantAdminAsync(server, token, email, reason, call), cancellationToken);
        Status = done.Succeeded ? string.Empty : PlatformText.Of(done);
        if (done.Succeeded)
        {
            NewAdminEmail = string.Empty;
            await RefreshAsync(cancellationToken);
        }
    }

    [RelayCommand]
    private async Task CopyPasswordAsync()
    {
        if (Password is not null)
        {
            await _clipboard.SetTextAsync(Password);
            Status = AppResources.AdminPasswordCopied;
        }
    }

    [RelayCommand]
    private void HidePassword()
    {
        Password = null;
        PasswordFor = string.Empty;
    }

    internal async Task SuspendAsync(PlatformBoxViewModel box, CancellationToken cancellationToken)
    {
        bool suspend = !box.IsSuspended;
        if (suspend && !await _dialogs.ConfirmAsync(box.Name, AppResources.PlatformSuspendQuestion, AppResources.AdminSuspend, AppResources.Cancel))
        {
            return;
        }

        if (await ReasonAsync() is not string reason)
        {
            return;
        }

        CloudReply<bool> done = await _platform.RunAsync((api, server, token, call) => api.SuspendBoxAsync(server, token, box.Id, suspend, reason, call), cancellationToken);
        Status = done.Succeeded ? string.Empty : PlatformText.Of(done);
        await RefreshAsync(cancellationToken);
    }

    internal async Task AssignManagerAsync(PlatformBoxViewModel box, CancellationToken cancellationToken)
    {
        string? email = await _dialogs.PromptAsync(box.Name, AppResources.PlatformManagerEmailQuestion, AppResources.PlatformAssignManager, AppResources.Cancel, 200);
        if (string.IsNullOrWhiteSpace(email) || await ReasonAsync() is not string reason)
        {
            return;
        }

        CloudReply<CloudManager> assigned = await _platform.RunAsync((api, server, token, call) => api.AssignManagerAsync(server, token, box.Id, email.Trim(), null, reason, call), cancellationToken);
        if (assigned.Value is { } done)
        {
            ShowPassword(done);
            await RefreshAsync(cancellationToken);
            return;
        }

        Status = PlatformText.Of(assigned);
    }

    internal async Task RevokeAdminAsync(PlatformAdminRowViewModel admin, CancellationToken cancellationToken)
    {
        if (!await _dialogs.ConfirmAsync(admin.Name, AppResources.PlatformRevokeAdminQuestion, AppResources.PlatformRevokeAdmin, AppResources.Cancel)
            || await ReasonAsync() is not string reason)
        {
            return;
        }

        CloudReply<bool> done = await _platform.RunAsync((api, server, token, call) => api.RevokeAdminAsync(server, token, admin.Id, reason, call), cancellationToken);
        Status = done.Succeeded ? string.Empty : PlatformText.Of(done);
        await RefreshAsync(cancellationToken);
    }

    internal bool IsMe(Guid userId) => userId == _me;

    /// <summary>Why: it goes to the audit with the action. Empty when the admin cancels.</summary>
    private async Task<string?> ReasonAsync()
    {
        string? reason = await _dialogs.PromptAsync(AppResources.PlatformReasonTitle, AppResources.PlatformReasonMessage, AppResources.PlatformReasonGo, AppResources.Cancel, 200);
        if (string.IsNullOrWhiteSpace(reason))
        {
            Status = AppResources.PlatformReasonRequired;
            return null;
        }

        return reason.Trim();
    }

    private void ShowAccount(CloudPlatformAccount? account)
    {
        Account = account;
        AccountText = account is null ? string.Empty
            : string.Join(" · ", new[]
            {
                account.DisplayName,
                account.IsBlocked ? AppResources.PlatformBlocked : AppResources.PlatformActive,
                account.IsPlatformAdmin ? AppResources.PlatformIsAdmin : string.Empty,
                account.LockedUntil is DateTimeOffset until && until > DateTimeOffset.UtcNow ? Localized.Format(AppResources.PlatformLockedUntil, until.ToLocalTime().ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture)) : string.Empty,
            }.Where(part => part.Length > 0));
    }

    private void ShowPassword(CloudManager manager)
    {
        Password = manager.TemporaryPassword;
        PasswordFor = manager.TemporaryPassword is null ? string.Empty : Localized.Format(AppResources.AdminPasswordFor, manager.Email);
        Status = manager.TemporaryPassword is null ? Localized.Format(AppResources.PlatformExistingManager, manager.Email) : string.Empty;
    }

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        CloudReply<IReadOnlyList<CloudPlatformBox>> boxes = await _platform.RunAsync((api, server, token, call) => api.BoxesAsync(server, token, call), cancellationToken);
        CloudReply<IReadOnlyList<CloudPlatformAdmin>> admins = await _platform.RunAsync((api, server, token, call) => api.AdminsAsync(server, token, call), cancellationToken);
        if (boxes.Value is { } list)
        {
            Boxes.Clear();
            foreach (CloudPlatformBox box in list.OrderBy(box => box.IsSuspended).ThenBy(box => box.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                Boxes.Add(new PlatformBoxViewModel(box, this));
            }
        }

        if (admins.Value is { } people)
        {
            Admins.Clear();
            foreach (CloudPlatformAdmin admin in people.OrderBy(admin => admin.DisplayName, StringComparer.CurrentCultureIgnoreCase))
            {
                Admins.Add(new PlatformAdminRowViewModel(admin, this));
            }
        }

        if (!boxes.Succeeded)
        {
            Status = PlatformText.Of(boxes);
        }
    }
}

public sealed partial class PlatformBoxViewModel(CloudPlatformBox box, PlatformViewModel platform)
{
    public Guid Id { get; } = box.Id;

    public string Name { get; } = box.Name;

    public bool IsSuspended { get; } = box.IsSuspended;

    public string Detail { get; } = Localized.Format(AppResources.PlatformBoxDetail, box.MemberCount, box.ManagerEmails.Count == 0 ? AppResources.PlatformNoManager : string.Join(", ", box.ManagerEmails))
        + (box.IsSuspended ? $" · {AppResources.AdminSuspended}" : string.Empty);

    public string SuspendText { get; } = box.IsSuspended ? AppResources.AdminReactivate : AppResources.AdminSuspend;

    [RelayCommand]
    private Task SuspendAsync(CancellationToken cancellationToken) => platform.SuspendAsync(this, cancellationToken);

    [RelayCommand]
    private Task AssignManagerAsync(CancellationToken cancellationToken) => platform.AssignManagerAsync(this, cancellationToken);
}

public sealed partial class PlatformAdminRowViewModel(CloudPlatformAdmin admin, PlatformViewModel platform)
{
    public Guid Id { get; } = admin.Id;

    public string Name { get; } = platform.IsMe(admin.Id) ? $"{admin.DisplayName} ({AppResources.AdminYou})" : admin.DisplayName;

    public string Email { get; } = admin.Email;

    [RelayCommand]
    private Task RevokeAsync(CancellationToken cancellationToken) => platform.RevokeAdminAsync(this, cancellationToken);
}

/// <summary>What the server said about a platform action.</summary>
public static class PlatformText
{
    public static string Of<T>(CloudReply<T> reply)
    {
        ArgumentNullException.ThrowIfNull(reply);
        return reply.Code switch
        {
            "reason_required" => AppResources.PlatformReasonRequired,
            "last_platform_admin" => AppResources.PlatformLastAdmin,
            "not_found" => AppResources.PlatformNotFound,
            _ => AdminText.Of(reply),
        };
    }
}

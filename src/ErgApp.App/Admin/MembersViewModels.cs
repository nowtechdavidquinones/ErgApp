using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

using BoxAdminService = ErgApp.Application.Cloud.BoxAdmin;

namespace ErgApp.App.Admin;

/// <summary>
/// The box's people, for those who manage it: add someone (a new account gets a temporary password, shown once
/// here), give or take coaching and managing, suspend, reset a password or remove. The server keeps a box from
/// being left without anyone to manage it.
/// </summary>
public sealed partial class MembersViewModel : ObservableObject
{
    private readonly BoxAdminService _admin;
    private readonly AdminSelection _selection;
    private readonly IDialogs _dialogs;
    private readonly IClipboard _clipboard;
    private Guid? _me;

    public MembersViewModel(BoxAdminService admin, AdminSelection selection, IDialogs dialogs, IClipboard clipboard)
    {
        _admin = admin;
        _selection = selection;
        _dialogs = dialogs;
        _clipboard = clipboard;
        NewEmail = NewName = Status = PasswordFor = string.Empty;
    }

    public ObservableCollection<MemberViewModel> Members { get; } = [];

    [ObservableProperty]
    public partial string NewEmail { get; set; }

    [ObservableProperty]
    public partial string NewName { get; set; }

    [ObservableProperty]
    public partial bool NewIsCoach { get; set; }

    [ObservableProperty]
    public partial bool NewCanManage { get; set; }

    /// <summary>A temporary password just given out: shown once, never stored.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPassword))]
    public partial string? Password { get; private set; }

    public bool HasPassword => Password is not null;

    [ObservableProperty]
    public partial string PasswordFor { get; private set; }

    [ObservableProperty]
    public partial string Status { get; private set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        CloudBox? box = await _admin.MyBoxAsync(cancellationToken);
        if (box is null || !box.CanManage)
        {
            Status = AppResources.AdminNoRole;
            return;
        }

        _selection.BoxId = box.BoxId;
        _me = await _admin.MeAsync(cancellationToken);
        await RefreshAsync(cancellationToken);
    }

    [RelayCommand]
    private async Task AddAsync(CancellationToken cancellationToken)
    {
        string email = NewEmail.Trim();
        string? name = string.IsNullOrWhiteSpace(NewName) ? null : NewName.Trim();
        Guid boxId = _selection.BoxId;
        bool canManage = NewCanManage;
        bool isCoach = NewIsCoach;
        AdminResult<CloudNewMember> added = await _admin.RunAsync((api, server, token, call) => api.AddMemberAsync(server, token, boxId, email, name, canManage, isCoach, call), cancellationToken);
        if (added.Value is not { } member)
        {
            Status = AdminText.Of(added);
            return;
        }

        NewEmail = NewName = string.Empty;
        NewIsCoach = NewCanManage = false;
        ShowPassword(member.Email, member.TemporaryPassword);
        Status = member.TemporaryPassword is null ? AppResources.AdminExistingAccountAdded : string.Empty;
        await RefreshAsync(cancellationToken);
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

    internal bool IsMe(Guid userId) => userId == _me;

    internal async Task ChangeAsync(MemberViewModel member, bool canManage, bool isCoach, CancellationToken cancellationToken)
    {
        Guid boxId = _selection.BoxId;
        AdminResult<bool> changed = await _admin.RunAsync((api, server, token, call) => api.ChangePermissionsAsync(server, token, boxId, member.UserId, canManage, isCoach, call), cancellationToken);
        await AfterAsync(changed, cancellationToken);
    }

    internal async Task SuspendAsync(MemberViewModel member, CancellationToken cancellationToken)
    {
        bool suspend = !member.IsSuspended;
        if (suspend && !await _dialogs.ConfirmAsync(member.Name, AppResources.AdminSuspendQuestion, AppResources.AdminSuspend, AppResources.Cancel))
        {
            return;
        }

        Guid boxId = _selection.BoxId;
        AdminResult<bool> done = await _admin.RunAsync((api, server, token, call) => api.SuspendAsync(server, token, boxId, member.UserId, suspend, call), cancellationToken);
        await AfterAsync(done, cancellationToken);
    }

    internal async Task ResetPasswordAsync(MemberViewModel member, CancellationToken cancellationToken)
    {
        if (!await _dialogs.ConfirmAsync(member.Name, AppResources.AdminResetQuestion, AppResources.AdminResetPassword, AppResources.Cancel))
        {
            return;
        }

        Guid boxId = _selection.BoxId;
        AdminResult<string> reset = await _admin.RunAsync((api, server, token, call) => api.ResetPasswordAsync(server, token, boxId, member.UserId, call), cancellationToken);
        if (reset.Value is { } password)
        {
            ShowPassword(member.Email ?? member.Name, password);
            Status = string.Empty;
            return;
        }

        Status = AdminText.Of(reset);
    }

    internal async Task RemoveAsync(MemberViewModel member, CancellationToken cancellationToken)
    {
        if (!await _dialogs.ConfirmAsync(member.Name, AppResources.AdminRemoveQuestion, AppResources.AdminRemove, AppResources.Cancel))
        {
            return;
        }

        Guid boxId = _selection.BoxId;
        AdminResult<bool> removed = await _admin.RunAsync((api, server, token, call) => api.RemoveMemberAsync(server, token, boxId, member.UserId, call), cancellationToken);
        await AfterAsync(removed, cancellationToken);
    }

    private async Task AfterAsync(AdminResult<bool> result, CancellationToken cancellationToken)
    {
        Status = result.Succeeded ? string.Empty : AdminText.Of(result);
        await RefreshAsync(cancellationToken);
    }

    private void ShowPassword(string who, string? password)
    {
        Password = password;
        PasswordFor = password is null ? string.Empty : Localized.Format(AppResources.AdminPasswordFor, who);
    }

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        Guid boxId = _selection.BoxId;
        AdminResult<IReadOnlyList<CloudMember>> members = await _admin.RunAsync((api, server, token, call) => api.MembersAsync(server, token, boxId, call), cancellationToken);
        if (members.Value is null)
        {
            Status = AdminText.Of(members);
            return;
        }

        Members.Clear();
        foreach (CloudMember member in members.Value.OrderBy(member => member.IsSuspended).ThenBy(member => member.DisplayName, StringComparer.CurrentCultureIgnoreCase))
        {
            Members.Add(new MemberViewModel(member, this));
        }
    }
}

public sealed partial class MemberViewModel(CloudMember member, MembersViewModel members) : ObservableObject
{
    public Guid UserId { get; } = member.UserId;

    /// <summary>The account using the app: its own password is changed from the account page, not reset here.</summary>
    public bool IsMe { get; } = members.IsMe(member.UserId);

    public bool CanReset => !IsMe;

    public string Name { get; } = members.IsMe(member.UserId) ? $"{member.DisplayName} ({AppResources.AdminYou})" : member.DisplayName;

    public string? Email { get; } = member.Email;

    public bool IsCoach { get; } = member.IsCoach;

    public bool CanManage { get; } = member.CanManage;

    public bool IsSuspended { get; } = member.IsSuspended;

    public string RoleText { get; } = member.IsSuspended
        ? AppResources.AdminSuspended
        : member.CanManage && member.IsCoach ? AppResources.AdminRoleBoth
        : member.CanManage ? AppResources.AdminRoleManager
        : member.IsCoach ? AppResources.AdminRoleCoach
        : AppResources.AdminRoleAthlete;

    public string CoachText => IsCoach ? AppResources.AdminTakeCoach : AppResources.AdminMakeCoach;

    public string ManagerText => CanManage ? AppResources.AdminTakeManager : AppResources.AdminMakeManager;

    public string SuspendText => IsSuspended ? AppResources.AdminReactivate : AppResources.AdminSuspend;

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

    [RelayCommand]
    private Task ToggleCoachAsync(CancellationToken cancellationToken) => members.ChangeAsync(this, CanManage, !IsCoach, cancellationToken);

    [RelayCommand]
    private Task ToggleManagerAsync(CancellationToken cancellationToken) => members.ChangeAsync(this, !CanManage, IsCoach, cancellationToken);

    [RelayCommand]
    private Task SuspendAsync(CancellationToken cancellationToken) => members.SuspendAsync(this, cancellationToken);

    [RelayCommand]
    private Task ResetPasswordAsync(CancellationToken cancellationToken) => members.ResetPasswordAsync(this, cancellationToken);

    [RelayCommand]
    private Task RemoveAsync(CancellationToken cancellationToken) => members.RemoveAsync(this, cancellationToken);
}

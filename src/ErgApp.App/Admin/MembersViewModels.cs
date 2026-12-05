using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

using BoxAdminService = ErgApp.Application.Cloud.BoxAdmin;

namespace ErgApp.App.Admin;

/// <summary>
/// The box's people, for those who manage it, ready for a few hundred: the code athletes use to ask to join (and
/// those waiting to be accepted), a search by name or email with filters, and each person's actions. Adding someone
/// by hand stays (a new account gets a temporary password, shown once here). The server keeps a box from being left
/// without anyone to manage it.
/// </summary>
public sealed partial class MembersViewModel : ObservableObject
{
    private readonly BoxAdminService _admin;
    private readonly AdminSelection _selection;
    private readonly IDialogs _dialogs;
    private readonly IClipboard _clipboard;
    private readonly IShare _share;
    private readonly List<MemberViewModel> _all = [];
    private Guid? _me;
    private string _boxName = string.Empty;

    private readonly INavigator? _navigator;

    public MembersViewModel(BoxAdminService admin, AdminSelection selection, IDialogs dialogs, IClipboard clipboard, IShare share, INavigator? navigator = null)
    {
        _navigator = navigator;
        _admin = admin;
        _selection = selection;
        _dialogs = dialogs;
        _clipboard = clipboard;
        _share = share;
        NewEmail = NewName = Status = PasswordFor = string.Empty;
        Filters =
        [
            new(() => AppResources.MembersAll, 0, ChooseFilter),
            new(() => AppResources.MembersCoaches, 1, ChooseFilter),
            new(() => AppResources.MembersManagers, 2, ChooseFilter),
            new(() => AppResources.MembersSuspended, 3, ChooseFilter),
        ];
        Filters[0].IsSelected = true;
    }

    /// <summary>The members that match the search and the filter; those waiting to be accepted are in <see cref="Requests"/>.</summary>
    public ObservableCollection<MemberViewModel> Members { get; } = [];

    /// <summary>Asked to join with the box's code, waiting for a manager.</summary>
    public ObservableCollection<MemberViewModel> Requests { get; } = [];

    public IReadOnlyList<Workout.Editor.OptionViewModel> Filters { get; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CountText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string RequestsTitle { get; private set; } = string.Empty;

    public bool HasRequests => Requests.Count > 0;

    /// <summary>The code athletes use to ask to join, as read out (ABCD-2345); null while closed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasJoinCode), nameof(IsCodeClosed), nameof(JoinCodeText), nameof(NewCodeText))]
    public partial string? JoinCode { get; private set; }

    public bool HasJoinCode => JoinCode is not null;

    public bool IsCodeClosed => JoinCode is null;

    public string JoinCodeText => JoinCode is string code ? $"{code[..4]}-{code[4..]}" : AppResources.MembersJoinClosed;

    public string NewCodeText => HasJoinCode ? AppResources.MembersJoinNew : AppResources.MembersJoinOpen;

    /// <summary>The form to add someone by hand, folded away: most people join with the code.</summary>
    [ObservableProperty]
    public partial bool IsAdding { get; private set; }

    partial void OnSearchTextChanged(string value) => Filter();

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
        _boxName = box.Name;
        _me = await _admin.MeAsync(cancellationToken);
        await RefreshAsync(cancellationToken);
        Guid boxId = box.BoxId;
        CloudReply<string?> code = await _admin.RunAsync((api, server, token, call) => api.JoinCodeAsync(server, token, boxId, call), cancellationToken);
        JoinCode = code.Value;
    }

    [RelayCommand]
    private void ToggleAdding() => IsAdding = !IsAdding;

    /// <summary>A new code: joining opens, or the old one (shared too widely) stops working.</summary>
    [RelayCommand]
    private async Task NewCodeAsync(CancellationToken cancellationToken)
    {
        if (HasJoinCode && !await _dialogs.ConfirmAsync(AppResources.MembersJoinTitle, AppResources.MembersJoinNewQuestion, AppResources.MembersJoinNew, AppResources.Cancel))
        {
            return;
        }

        Guid boxId = _selection.BoxId;
        CloudReply<string> code = await _admin.RunAsync((api, server, token, call) => api.NewJoinCodeAsync(server, token, boxId, call), cancellationToken);
        Status = code.Succeeded ? string.Empty : AdminText.Of(code);
        JoinCode = code.Value ?? JoinCode;
    }

    [RelayCommand]
    private async Task CloseCodeAsync(CancellationToken cancellationToken)
    {
        if (!await _dialogs.ConfirmAsync(AppResources.MembersJoinTitle, AppResources.MembersJoinCloseQuestion, AppResources.MembersJoinClose, AppResources.Cancel))
        {
            return;
        }

        Guid boxId = _selection.BoxId;
        CloudReply<bool> closed = await _admin.RunAsync((api, server, token, call) => api.CloseJoinCodeAsync(server, token, boxId, call), cancellationToken);
        Status = closed.Succeeded ? string.Empty : AdminText.Of(closed);
        JoinCode = closed.Succeeded ? null : JoinCode;
    }

    [RelayCommand]
    private async Task CopyCodeAsync()
    {
        if (JoinCode is not null)
        {
            await _clipboard.SetTextAsync(JoinCodeText);
            Status = AppResources.MembersCodeCopied;
        }
    }

    /// <summary>The code with what to do with it, for the box's group or a message.</summary>
    [RelayCommand]
    private async Task ShareCodeAsync(CancellationToken cancellationToken)
    {
        if (JoinCode is null)
        {
            return;
        }

        string server = await _admin.ServerHostAsync(cancellationToken) ?? string.Empty;
        await _share.RequestAsync(new ShareTextRequest
        {
            Title = AppResources.MembersJoinTitle,
            Text = Localized.Format(AppResources.MembersJoinShareText, _boxName, server, JoinCodeText),
        });
    }

    [RelayCommand]
    private async Task AddAsync(CancellationToken cancellationToken)
    {
        string email = NewEmail.Trim();
        string? name = string.IsNullOrWhiteSpace(NewName) ? null : NewName.Trim();
        Guid boxId = _selection.BoxId;
        bool canManage = NewCanManage;
        bool isCoach = NewIsCoach;
        CloudReply<CloudNewMember> added = await _admin.RunAsync((api, server, token, call) => api.AddMemberAsync(server, token, boxId, email, name, canManage, isCoach, call), cancellationToken);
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

    /// <summary>The member's history in the box (what they shared with it).</summary>
    internal Task OpenHistoryAsync(MemberViewModel member)
    {
        _selection.Athlete = (member.UserId, member.DisplayName);
        return _navigator?.GoToAsync(Routes.AthleteHistory) ?? Task.CompletedTask;
    }

    internal async Task ChangeAsync(MemberViewModel member, bool canManage, bool isCoach, CancellationToken cancellationToken)
    {
        Guid boxId = _selection.BoxId;
        CloudReply<bool> changed = await _admin.RunAsync((api, server, token, call) => api.ChangePermissionsAsync(server, token, boxId, member.UserId, canManage, isCoach, call), cancellationToken);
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
        CloudReply<bool> done = await _admin.RunAsync((api, server, token, call) => api.SuspendAsync(server, token, boxId, member.UserId, suspend, call), cancellationToken);
        await AfterAsync(done, cancellationToken);
    }

    internal async Task ResetPasswordAsync(MemberViewModel member, CancellationToken cancellationToken)
    {
        if (!await _dialogs.ConfirmAsync(member.Name, AppResources.AdminResetQuestion, AppResources.AdminResetPassword, AppResources.Cancel))
        {
            return;
        }

        Guid boxId = _selection.BoxId;
        CloudReply<string> reset = await _admin.RunAsync((api, server, token, call) => api.ResetPasswordAsync(server, token, boxId, member.UserId, call), cancellationToken);
        if (reset.Value is { } password)
        {
            ShowPassword(member.Email ?? member.Name, password);
            Status = string.Empty;
            return;
        }

        Status = AdminText.Of(reset);
    }

    internal async Task AcceptAsync(MemberViewModel member, CancellationToken cancellationToken)
    {
        Guid boxId = _selection.BoxId;
        CloudReply<bool> accepted = await _admin.RunAsync((api, server, token, call) => api.AcceptMemberAsync(server, token, boxId, member.UserId, call), cancellationToken);
        await AfterAsync(accepted, cancellationToken);
    }

    internal async Task RejectAsync(MemberViewModel member, CancellationToken cancellationToken)
    {
        if (!await _dialogs.ConfirmAsync(member.Name, AppResources.MembersRejectQuestion, AppResources.MembersReject, AppResources.Cancel))
        {
            return;
        }

        Guid boxId = _selection.BoxId;
        CloudReply<bool> rejected = await _admin.RunAsync((api, server, token, call) => api.RemoveMemberAsync(server, token, boxId, member.UserId, call), cancellationToken);
        await AfterAsync(rejected, cancellationToken);
    }

    internal async Task RemoveAsync(MemberViewModel member, CancellationToken cancellationToken)
    {
        if (!await _dialogs.ConfirmAsync(member.Name, AppResources.AdminRemoveQuestion, AppResources.AdminRemove, AppResources.Cancel))
        {
            return;
        }

        Guid boxId = _selection.BoxId;
        CloudReply<bool> removed = await _admin.RunAsync((api, server, token, call) => api.RemoveMemberAsync(server, token, boxId, member.UserId, call), cancellationToken);
        await AfterAsync(removed, cancellationToken);
    }

    private async Task AfterAsync(CloudReply<bool> result, CancellationToken cancellationToken)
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
        CloudReply<IReadOnlyList<CloudMember>> members = await _admin.RunAsync((api, server, token, call) => api.MembersAsync(server, token, boxId, call), cancellationToken);
        if (members.Value is null)
        {
            Status = AdminText.Of(members);
            return;
        }

        _all.Clear();
        Requests.Clear();
        foreach (CloudMember member in members.Value.OrderBy(member => member.IsSuspended).ThenBy(member => member.DisplayName, StringComparer.CurrentCultureIgnoreCase))
        {
            (member.IsPending ? (ICollection<MemberViewModel>)Requests : _all).Add(new MemberViewModel(member, this));
        }

        RequestsTitle = Localized.Format(AppResources.MembersRequests, Requests.Count);
        OnPropertyChanged(nameof(HasRequests));
        Filter();
    }

    private void ChooseFilter(Workout.Editor.OptionViewModel chosen)
    {
        foreach (Workout.Editor.OptionViewModel option in Filters)
        {
            option.IsSelected = ReferenceEquals(option, chosen);
        }

        Filter();
    }

    /// <summary>The members whose name or email has the words searched, of the kind chosen.</summary>
    private void Filter()
    {
        int kind = Filters.FirstOrDefault(option => option.IsSelected)?.Value ?? 0;
        string words = SearchText.Trim();
        Members.Clear();
        foreach (MemberViewModel member in _all.Where(member =>
            (kind switch { 1 => member.IsCoach, 2 => member.CanManage, 3 => member.IsSuspended, _ => true })
            && (words.Length == 0
                || member.Name.Contains(words, StringComparison.CurrentCultureIgnoreCase)
                || member.Email?.Contains(words, StringComparison.CurrentCultureIgnoreCase) == true)))
        {
            Members.Add(member);
        }

        CountText = Members.Count == _all.Count
            ? Localized.Format(AppResources.MembersCount, _all.Count)
            : Localized.Format(AppResources.MembersCountFiltered, Members.Count, _all.Count);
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

    public string DisplayName { get; } = member.DisplayName;

    [RelayCommand]
    private Task OpenHistoryAsync() => members.OpenHistoryAsync(this);

    public bool IsCoach { get; } = member.IsCoach;

    public bool CanManage { get; } = member.CanManage;

    public bool IsSuspended { get; } = member.IsSuspended;

    public bool IsPending { get; } = member.IsPending;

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

    [RelayCommand]
    private Task AcceptAsync(CancellationToken cancellationToken) => members.AcceptAsync(this, cancellationToken);

    [RelayCommand]
    private Task RejectAsync(CancellationToken cancellationToken) => members.RejectAsync(this, cancellationToken);
}

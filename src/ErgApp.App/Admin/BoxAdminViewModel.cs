using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

using BoxAdminService = ErgApp.Application.Cloud.BoxAdmin;

namespace ErgApp.App.Admin;

/// <summary>
/// The management tab: what the box's coaches and managers can do from the phone, by role, and the way in to the
/// platform for its admins. The tab only shows for them; the server checks every action anyway.
/// </summary>
public sealed partial class BoxAdminViewModel : ObservableObject
{
    private readonly BoxAdminService _admin;
    private readonly INavigator _navigator;
    private Guid _boxId;

    private readonly AdminSelection _selection;

    public BoxAdminViewModel(BoxAdminService admin, INavigator navigator, AdminSelection selection)
    {
        _admin = admin;
        _navigator = navigator;
        _selection = selection;
        BoxName = RoleText = Status = NameText = TimeZoneText = PendingText = string.Empty;
    }

    [ObservableProperty]
    public partial string BoxName { get; private set; }

    [ObservableProperty]
    public partial string RoleText { get; private set; }

    /// <summary>The account coaches or manages a box: its cards show.</summary>
    [ObservableProperty]
    public partial bool HasBox { get; private set; }

    [ObservableProperty]
    public partial bool RunsPlatform { get; private set; }

    [ObservableProperty]
    public partial bool IsCoach { get; private set; }

    [ObservableProperty]
    public partial bool CanManage { get; private set; }

    [ObservableProperty]
    public partial string NameText { get; set; }

    [ObservableProperty]
    public partial string TimeZoneText { get; set; }

    [ObservableProperty]
    public partial string PendingText { get; private set; }

    /// <summary>People who asked to join with the code and wait for a manager; empty when nobody does.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRequests))]
    public partial string RequestsText { get; private set; } = string.Empty;

    public bool HasRequests => RequestsText.Length > 0;

    /// <summary>The ages where each of the box's age groups starts, as typed: «19, 30, 40, 50, 60, 70».</summary>
    [ObservableProperty]
    public partial string AgeLimitsText { get; set; } = string.Empty;

    /// <summary>New WODs and challenges start with their ranking hidden from athletes until they close.</summary>
    [ObservableProperty]
    public partial bool HideRankingsByDefault { get; set; }

    [ObservableProperty]
    public partial string Status { get; private set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        RunsPlatform = (await _admin.AccessAsync(cancellationToken)).RunsPlatform;
        CloudBox? box = await _admin.MyBoxAsync(cancellationToken);
        HasBox = box is not null;
        if (box is null)
        {
            IsCoach = CanManage = false;
            Status = RunsPlatform ? string.Empty : AppResources.AdminNoRole;
            return;
        }

        _boxId = box.BoxId;
        BoxName = box.Name;
        IsCoach = box.IsCoach;
        CanManage = box.CanManage;
        RoleText = box.CanManage && box.IsCoach ? AppResources.AdminRoleBoth : box.CanManage ? AppResources.AdminRoleManager : AppResources.AdminRoleCoach;
        CloudReply<CloudBoxInfo> info = await _admin.RunAsync((api, server, token, call) => api.BoxAsync(server, token, _boxId, call), cancellationToken);
        if (info.Value is { } details)
        {
            NameText = details.Name;
            TimeZoneText = details.TimeZone;
            HideRankingsByDefault = _selection.HidesRankingsByDefault = details.HidesRankingsByDefault;
            AgeLimitsText = string.Join(", ", details.AgeLimits ?? []);
        }

        if (box.IsCoach)
        {
            CloudReply<IReadOnlyList<CloudPendingResult>> pending = await _admin.RunAsync((api, server, token, call) => api.PendingAsync(server, token, _boxId, call), cancellationToken);
            PendingText = pending.Value is { } list ? Localized.Format(AppResources.AdminPendingCount, list.Count) : string.Empty;
        }

        if (box.CanManage)
        {
            CloudReply<IReadOnlyList<CloudMember>> members = await _admin.RunAsync((api, server, token, call) => api.MembersAsync(server, token, _boxId, call), cancellationToken);
            int waiting = members.Value?.Count(member => member.IsPending) ?? 0;
            RequestsText = waiting == 0 ? string.Empty : Localized.Format(AppResources.AdminJoinRequests, waiting);
        }

        Status = AdminText.Of(info);
    }

    [RelayCommand]
    private Task PlanWodsAsync() => _navigator.GoToAsync(Routes.WodPlanner);

    [RelayCommand]
    private Task ChallengesAsync() => _navigator.GoToAsync(Routes.ChallengesAdmin);

    [RelayCommand]
    private Task AnnouncementsAsync() => _navigator.GoToAsync(Routes.AnnouncementsAdmin);

    [RelayCommand]
    private Task StatsAsync() => _navigator.GoToAsync(Routes.BoxStats);

    [RelayCommand]
    private Task ReviewAsync() => _navigator.GoToAsync(Routes.Review);

    [RelayCommand]
    private Task MembersAsync() => _navigator.GoToAsync(Routes.Members);

    /// <summary>The box's live session and its screen; coaches and managers run it.</summary>
    [RelayCommand]
    private Task LiveAsync() => _navigator.GoToAsync(Routes.LiveControl);

    [RelayCommand]
    private Task ResultsAsync() => _navigator.GoToAsync(Routes.BoxResults);

    [RelayCommand]
    private Task PlatformAsync() => _navigator.GoToAsync(Routes.Platform);

    [RelayCommand]
    private Task BoxDataAsync() => _navigator.GoToAsync(Routes.BoxData);

    [RelayCommand]
    private async Task SaveBoxAsync(CancellationToken cancellationToken)
    {
        CloudReply<bool> renamed = await _admin.RunAsync((api, server, token, call) => api.RenameAsync(server, token, _boxId, NameText.Trim(), call), cancellationToken);
        if (!renamed.Succeeded)
        {
            Status = AdminText.Of(renamed);
            return;
        }

        CloudReply<bool> zone = await _admin.RunAsync((api, server, token, call) => api.ChangeTimeZoneAsync(server, token, _boxId, TimeZoneText.Trim(), call), cancellationToken);
        if (!zone.Succeeded)
        {
            Status = AdminText.Of(zone);
            return;
        }

        if (!TryReadAgeLimits(out IReadOnlyList<int> limits))
        {
            Status = AppResources.AdminInvalidAgeGroups;
            return;
        }

        CloudReply<bool> ages = await _admin.RunAsync((api, server, token, call) => api.ChangeAgeGroupsAsync(server, token, _boxId, limits, call), cancellationToken);
        if (!ages.Succeeded)
        {
            Status = ages.Code == "invalid_age_groups" ? AppResources.AdminInvalidAgeGroups : AdminText.Of(ages);
            return;
        }

        bool hidden = HideRankingsByDefault;
        CloudReply<bool> rankings = await _admin.RunAsync((api, server, token, call) => api.ChangeRankingDefaultAsync(server, token, _boxId, hidden, call), cancellationToken);
        if (rankings.Succeeded)
        {
            _selection.HidesRankingsByDefault = hidden;
        }

        Status = rankings.Succeeded ? AppResources.AdminSaved : AdminText.Of(rankings);
        BoxName = NameText.Trim();
    }

    private bool TryReadAgeLimits(out IReadOnlyList<int> limits)
    {
        List<int> read = [];
        foreach (string part in AgeLimitsText.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int age))
            {
                limits = [];
                return false;
            }

            read.Add(age);
        }

        limits = read.Count == 0 ? [19, 30, 40, 50, 60, 70] : read;
        return true;
    }
}

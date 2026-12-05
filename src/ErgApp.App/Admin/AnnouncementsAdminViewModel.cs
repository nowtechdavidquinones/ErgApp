using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Navigation;
using ErgApp.Application.Cloud;

using BoxAdminService = ErgApp.Application.Cloud.BoxAdmin;

namespace ErgApp.App.Admin;

/// <summary>
/// The box's announcements for a coach, on one screen: a form on top to write a new one (the whole box is told) or
/// change the one tapped (nobody is told again), and the list below, expired ones too, to put them up again or take
/// them down.
/// </summary>
public sealed partial class AnnouncementsAdminViewModel : ObservableObject
{
    private readonly BoxAdminService _admin;
    private readonly BoxAnnouncements _announcements;
    private readonly IDialogs _dialogs;
    private readonly TimeProvider _timeProvider;
    private Guid _boxId;

    public AnnouncementsAdminViewModel(BoxAdminService admin, BoxAnnouncements announcements, IDialogs dialogs, TimeProvider timeProvider)
    {
        _admin = admin;
        _announcements = announcements;
        _dialogs = dialogs;
        _timeProvider = timeProvider;
        TitleText = Text = Status = string.Empty;
        LastDay = Today.AddDays(7).ToDateTime(TimeOnly.MinValue);
    }

    public ObservableCollection<AdminAnnouncementViewModel> Announcements { get; } = [];

    [ObservableProperty]
    public partial string TitleText { get; set; }

    [ObservableProperty]
    public partial string Text { get; set; }

    [ObservableProperty]
    public partial DateTime LastDay { get; set; }

    /// <summary>The one being changed; none while writing a new one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing), nameof(FormTitle), nameof(SaveText), nameof(SaveHint))]
    public partial CloudAnnouncement? Editing { get; private set; }

    public bool IsEditing => Editing is not null;

    public string FormTitle => IsEditing ? AppResources.AnnouncementEdit : AppResources.AnnouncementNew;

    public string SaveText => IsEditing ? AppResources.Save : AppResources.AnnouncementPost;

    public string SaveHint => IsEditing ? AppResources.AnnouncementChangeHint : AppResources.AnnouncementPushHint;

    public DateTime FirstAllowedDay => Today.ToDateTime(TimeOnly.MinValue);

    public DateTime LastAllowedDay => Today.AddDays(59).ToDateTime(TimeOnly.MinValue);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string Status { get; private set; }

    public bool HasStatus => Status.Length > 0;

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    private DateOnly Today => DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        CloudBox? box = await _admin.MyBoxAsync(cancellationToken);
        if (box is null || !box.IsCoach)
        {
            Status = AppResources.AdminNoRole;
            return;
        }

        _boxId = box.BoxId;
        CloudReply<IReadOnlyList<CloudAnnouncement>> all = await _announcements.AllAsync(box.BoxId, cancellationToken);
        Announcements.Clear();
        foreach (CloudAnnouncement announcement in all.Value ?? [])
        {
            Announcements.Add(new AdminAnnouncementViewModel(announcement, Edit, DeleteAsync));
        }

        IsEmpty = all.Succeeded && Announcements.Count == 0;
        Status = all.Succeeded ? string.Empty : AdminText.Of(all);
    }

    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        DateOnly lastDay = DateOnly.FromDateTime(LastDay);
        if (string.IsNullOrWhiteSpace(TitleText))
        {
            Status = AppResources.AnnouncementNoTitle;
            return;
        }

        if (lastDay < Today || lastDay > Today.AddDays(59))
        {
            Status = AppResources.AnnouncementDays;
            return;
        }

        DateTime endOfDay = lastDay.AddDays(1).ToDateTime(TimeOnly.MinValue);
        AnnouncementDraft draft = new(TitleText.Trim(), string.IsNullOrWhiteSpace(Text) ? null : Text.Trim(), new DateTimeOffset(endOfDay, _timeProvider.LocalTimeZone.GetUtcOffset(endOfDay)));
        bool isNew = Editing is null;
        CloudReply<CloudAnnouncement> saved = await _announcements.SaveAsync(_boxId, Editing?.Id, draft, cancellationToken);
        if (!saved.Succeeded)
        {
            Status = AdminText.Of(saved);
            return;
        }

        New();
        await LoadAsync(cancellationToken);
        Status = isNew ? AppResources.AnnouncementPosted : AppResources.AnnouncementChanged;
    }

    /// <summary>Back to writing a new one.</summary>
    [RelayCommand]
    private void New()
    {
        Editing = null;
        TitleText = Text = string.Empty;
        LastDay = Today.AddDays(7).ToDateTime(TimeOnly.MinValue);
    }

    private void Edit(CloudAnnouncement announcement)
    {
        Editing = announcement;
        TitleText = announcement.Title;
        Text = announcement.Text ?? string.Empty;
        DateOnly lastDay = DateOnly.FromDateTime(announcement.ExpiresAt.ToLocalTime().AddMinutes(-1).DateTime);
        // An expired one comes back for another week: putting it up again is why it was opened.
        LastDay = (lastDay < Today ? Today.AddDays(7) : lastDay).ToDateTime(TimeOnly.MinValue);
        Status = string.Empty;
    }

    private async Task DeleteAsync(CloudAnnouncement announcement)
    {
        if (!await _dialogs.ConfirmAsync(announcement.Title, AppResources.AnnouncementDeleteQuestion, AppResources.Delete, AppResources.Cancel))
        {
            return;
        }

        CloudReply<bool> deleted = await _announcements.DeleteAsync(_boxId, announcement.Id, CancellationToken.None);
        if (!deleted.Succeeded)
        {
            Status = AdminText.Of(deleted);
            return;
        }

        if (Editing?.Id == announcement.Id)
        {
            New();
        }

        await LoadAsync(CancellationToken.None);
    }
}

/// <summary>An announcement in the coach's list: shown until a day, or expired.</summary>
public sealed partial class AdminAnnouncementViewModel(CloudAnnouncement announcement, Action<CloudAnnouncement> edit, Func<CloudAnnouncement, Task> delete)
{
    public string Title { get; } = announcement.Title;

    public string Text { get; } = announcement.Text ?? string.Empty;

    public bool HasText => Text.Length > 0;

    public string StateText { get; } = announcement.IsShown
        ? Localized.Format(AppResources.AnnouncementUntil, announcement.ExpiresAt.ToLocalTime().AddMinutes(-1).ToString("ddd d MMM", CultureInfo.CurrentCulture))
        : AppResources.AnnouncementExpired;

    public bool IsShown { get; } = announcement.IsShown;

    [RelayCommand]
    private void Edit() => edit(announcement);

    [RelayCommand]
    private Task DeleteAsync() => delete(announcement);
}

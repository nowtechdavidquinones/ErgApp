using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Notices;

/// <summary>
/// The inbox: what happened that concerns the athlete, newest first. Opening it reads it all; what was unread stays
/// marked until the screen is left. Without network it shows the last one kept.
/// </summary>
public sealed partial class NoticesViewModel(Inbox inbox, NoticeWatcher watcher, ILocalNotifier notifier, INoticeSettings settings, TimeProvider timeProvider) : ObservableObject
{
    public ObservableCollection<NoticeRowViewModel> Items { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string Status { get; private set; } = string.Empty;

    public bool HasStatus => Status.Length > 0;

    /// <summary>Signed in and nothing to read: a calm empty page that says what will arrive here.</summary>
    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Status = AppResources.AccountBusy;
        InboxNow now = await inbox.LoadAsync(cancellationToken);
        DateTimeOffset moment = timeProvider.GetUtcNow();
        Items.Clear();
        foreach (CloudNotice notice in now.Page.Items)
        {
            Items.Add(new NoticeRowViewModel(notice, moment));
        }

        Status = now.Problem switch
        {
            CloudProblem.NotSignedIn or CloudProblem.Blocked or CloudProblem.SessionEnded => AppResources.NoticesSignedOut,
            _ when now.FromPhone => AppResources.NoticesFromPhone,
            _ => string.Empty,
        };
        IsEmpty = Status.Length == 0 && Items.Count == 0;

        if (!now.FromPhone && now.Problem == CloudProblem.None && now.Page.Unread > 0)
        {
            CloudReply<bool> read = await inbox.ReadAllAsync(cancellationToken);
            if (read.Succeeded)
            {
                watcher.AllRead(now.Page);
            }
        }

        if (settings.ShowOnPhone && now.Problem == CloudProblem.None)
        {
            await notifier.AskAsync();
        }
    }
}

/// <summary>One notice in the list.</summary>
public sealed class NoticeRowViewModel
{
    public NoticeRowViewModel(CloudNotice notice, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(notice);
        (Title, Text) = NoticeText.Of(notice);
        Icon = NoticeText.IconOf(notice);
        When = NoticeText.When(notice.CreatedAt, now);
        IsUnread = !notice.Read;
    }

    public string Icon { get; }

    public string Title { get; }

    public string Text { get; }

    public string When { get; }

    public bool IsUnread { get; }
}

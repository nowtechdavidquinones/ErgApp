using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Contests;

/// <summary>A contest between friends in a list.</summary>
public sealed partial class ContestCardViewModel(CloudContest contest, DateTimeOffset now, Func<CloudContest, Task> open)
{
    public string Title { get; } = contest.Title;

    public string WindowText { get; } = ContestText.Window(contest, now);

    public string DetailText { get; } = contest.IsMine
        ? Localized.Format(AppResources.ContestYoursWithPeople, contest.MemberCount)
        : Localized.Format(AppResources.ContestPeople, contest.MemberCount);

    public bool IsOpen { get; } = contest.IsOpenAt(now);

    [RelayCommand]
    private Task OpenAsync() => open(contest);
}

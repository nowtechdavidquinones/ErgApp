using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.History;
using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

using BoxAdminService = ErgApp.Application.Cloud.BoxAdmin;

namespace ErgApp.App.Admin;

/// <summary>
/// The box's numbers for a coach: members and who trained lately, this week against the last 12, this month's metres
/// per athlete (tap one for their history) and how many did each WOD of the last four weeks.
/// </summary>
public sealed partial class BoxStatsViewModel : ObservableObject
{
    private readonly BoxAdminService _admin;
    private readonly AdminSelection _selection;
    private readonly INavigator _navigator;

    public BoxStatsViewModel(BoxAdminService admin, AdminSelection selection, INavigator navigator)
    {
        _admin = admin;
        _selection = selection;
        _navigator = navigator;
        MembersText = ActiveText = WeekText = WeekDetail = MetersText = MetersDetail = Status = string.Empty;
        Weeks = new WeeklyBarsDrawing([], []);
    }

    [ObservableProperty]
    public partial string MembersText { get; private set; }

    [ObservableProperty]
    public partial string ActiveText { get; private set; }

    [ObservableProperty]
    public partial string WeekText { get; private set; }

    [ObservableProperty]
    public partial string WeekDetail { get; private set; }

    [ObservableProperty]
    public partial string MetersText { get; private set; }

    [ObservableProperty]
    public partial string MetersDetail { get; private set; }

    [ObservableProperty]
    public partial WeeklyBarsDrawing Weeks { get; private set; }

    public ObservableCollection<StatsAthleteViewModel> Athletes { get; } = [];

    public ObservableCollection<StatsWodViewModel> Wods { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string Status { get; private set; }

    public bool HasStatus => Status.Length > 0;

    [ObservableProperty]
    public partial bool HasStats { get; private set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        CloudBox? box = await _admin.MyBoxAsync(cancellationToken);
        if (box is null || !box.IsCoach)
        {
            Status = AppResources.AdminNoRole;
            return;
        }

        _selection.BoxId = box.BoxId;
        CloudReply<CloudBoxStats> reply = await _admin.RunAsync((api, server, token, call) => api.BoxStatsAsync(server, token, box.BoxId, call), cancellationToken);
        if (reply.Value is not CloudBoxStats stats || stats.Weeks.Count == 0)
        {
            Status = AdminText.Of(reply);
            HasStats = false;
            return;
        }

        CultureInfo culture = CultureInfo.CurrentCulture;
        CloudBoxWeek thisWeek = stats.Weeks[^1];
        MembersText = stats.Members.ToString(culture);
        ActiveText = Localized.Format(AppResources.StatsActive, stats.ActiveLast30Days);
        WeekText = thisWeek.Workouts.ToString(culture);
        WeekDetail = Localized.Format(AppResources.StatsWorkoutsBy, thisWeek.Athletes);
        MetersText = thisWeek.Meters.ToString("N0", culture);
        MetersDetail = Localized.Format(AppResources.StatsAverage, ((long)stats.Weeks.Average(week => week.Meters)).ToString("N0", culture));
        Weeks = new WeeklyBarsDrawing(
            [.. stats.Weeks.Select(week => (int)Math.Min(int.MaxValue, week.Meters))],
            [.. stats.Weeks.Select((week, index) => index % 4 == 3 ? week.Monday.ToString("d MMM", culture) : string.Empty)]);
        Athletes.Clear();
        int position = 0;
        foreach (CloudAthleteTotal athlete in stats.TopThisMonth)
        {
            Athletes.Add(new StatsAthleteViewModel(++position, athlete, OpenAthleteAsync));
        }

        Wods.Clear();
        foreach (CloudWodTurnout wod in stats.Wods)
        {
            Wods.Add(new StatsWodViewModel(wod));
        }

        Status = string.Empty;
        HasStats = true;
    }

    private Task OpenAthleteAsync(CloudAthleteTotal athlete)
    {
        _selection.Athlete = (athlete.UserId, athlete.DisplayName);
        return _navigator.GoToAsync(Routes.AthleteHistory);
    }
}

/// <summary>An athlete in this month's metres: position, name, metres and workouts; tapping opens their history.</summary>
public sealed partial class StatsAthleteViewModel(int position, CloudAthleteTotal athlete, Func<CloudAthleteTotal, Task> open)
{
    public string Position { get; } = position.ToString(CultureInfo.CurrentCulture);

    public string Name { get; } = athlete.DisplayName;

    public string Meters { get; } = athlete.Meters.ToString("N0", CultureInfo.CurrentCulture) + " m";

    public string Workouts { get; } = Localized.Format(AppResources.StatsWorkouts, athlete.Workouts);

    [RelayCommand]
    private Task OpenAsync() => open(athlete);
}

/// <summary>A WOD of the last four weeks and how many athletes did it.</summary>
public sealed class StatsWodViewModel(CloudWodTurnout wod)
{
    public string Title { get; } = wod.Title;

    public string Day { get; } = wod.Day.ToString("ddd d MMM", CultureInfo.CurrentCulture);

    public string Athletes { get; } = Localized.Format(AppResources.StatsAthletes, wod.Athletes);
}

using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout.Editor;
using ErgApp.Application.Cloud;
using ErgApp.Domain.Machines;

namespace ErgApp.App.Challenges;

/// <summary>How challenge figures are said.</summary>
public static class ChallengeFormat
{
    public static string Total(long total, CloudChallengeMetric metric) => metric switch
    {
        CloudChallengeMetric.Calories => $"{total.ToString("N0", CultureInfo.CurrentCulture)} cal",
        CloudChallengeMetric.Time => TimeSpan.FromMilliseconds(total) is var time && time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{time.Minutes}:{time.Seconds:00}",
        _ => $"{total.ToString("N0", CultureInfo.CurrentCulture)} m",
    };

    public static string Period(CloudChallenge challenge, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        string from = challenge.FirstDay.ToString("d MMM", CultureInfo.CurrentCulture);
        string to = challenge.LastDay.ToString("d MMM", CultureInfo.CurrentCulture);
        string period = $"{from} – {to}";
        if (challenge.FirstDay > today)
        {
            return Localized.Format(AppResources.ChallengeStartsIn, period, challenge.FirstDay.DayNumber - today.DayNumber);
        }

        int left = challenge.LastDay.DayNumber - today.DayNumber;
        return left == 0 ? Localized.Format(AppResources.ChallengeLastDay, period) : Localized.Format(AppResources.ChallengeDaysLeft, period, left);
    }

    public static string Machines(CloudChallenge challenge) => string.Join(" · ", challenge.Machines.Select(machine => machine switch
    {
        MachineType.RowErg => AppResources.ActivityRow,
        MachineType.SkiErg => AppResources.ActivitySki,
        _ => AppResources.ActivityBike,
    }));
}

/// <summary>A challenge in a list, with the athlete's progress when it is on.</summary>
public sealed partial class ChallengeCardViewModel
{
    private readonly Func<CloudChallenge, Task> _open;

    public ChallengeCardViewModel(CloudChallenge challenge, CloudChallengeStanding? standing, DateOnly today, Func<CloudChallenge, Task> open)
    {
        ArgumentNullException.ThrowIfNull(challenge);
        Challenge = challenge;
        _open = open;
        PeriodText = ChallengeFormat.Period(challenge, today);
        MachinesText = ChallengeFormat.Machines(challenge);
        if (standing is null)
        {
            ProgressText = challenge.FirstDay > today ? AppResources.ChallengeNotStarted : string.Empty;
            return;
        }

        string mine = ChallengeFormat.Total(standing.MyTotal, challenge.Metric);
        string goal = challenge.Goal is long target ? Localized.Format(AppResources.ChallengeOfGoal, mine, ChallengeFormat.Total(target, challenge.Metric)) : mine;
        ProgressText = standing.MyPosition is int place ? $"{goal} · {Localized.Format(AppResources.ChallengePlace, place)}" : goal;
        Progress = challenge.Goal is long total && total > 0 ? Math.Clamp((double)standing.MyTotal / total, 0, 1) : 0;
        HasGoal = challenge.Goal is > 0;
    }

    public CloudChallenge Challenge { get; }

    public string Name => Challenge.Name;

    public string PeriodText { get; }

    public string MachinesText { get; }

    public string ProgressText { get; }

    public double Progress { get; }

    public bool HasGoal { get; }

    [RelayCommand]
    private Task OpenAsync() => _open(Challenge);
}

/// <summary>The challenge the athlete opened, handed from the list to its page.</summary>
public sealed class ChallengeSelection
{
    public CloudChallenge? Current { get; set; }
}

/// <summary>A challenge with the athlete's total by machine and the box's ranking, filtered like Concept2's.</summary>
public sealed partial class ChallengeViewModel : ObservableObject
{
    private readonly ChallengeSelection _selection;
    private readonly BoxChallenges _challenges;
    private readonly CloudConnection _cloud;
    private readonly INavigator _navigator;
    private readonly TimeProvider _timeProvider;
    private CloudChallenge? _challenge;

    public ChallengeViewModel(ChallengeSelection selection, BoxChallenges challenges, CloudConnection cloud, INavigator navigator, TimeProvider timeProvider)
    {
        _cloud = cloud;
        _selection = selection;
        _challenges = challenges;
        _navigator = navigator;
        _timeProvider = timeProvider;
        Name = Description = PeriodText = MachinesText = MineText = Status = string.Empty;
        Sexes =
        [
            new(() => AppResources.RankingEverybody, 0, Choose),
            new(() => AppResources.RankingWomen, 1, Choose),
            new(() => AppResources.RankingMen, 2, Choose),
        ];
        Sexes[0].IsSelected = true;
        Ages = new Wods.AgeFilter(() => _ = LoadStandingAsync(CancellationToken.None));
    }

    /// <summary>All ages or one of the box's age groups.</summary>
    public Wods.AgeFilter Ages { get; }

    [ObservableProperty]
    public partial string Name { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDescription))]
    public partial string Description { get; private set; }

    public bool HasDescription => Description.Length > 0;

    [ObservableProperty]
    public partial string PeriodText { get; private set; }

    [ObservableProperty]
    public partial string MachinesText { get; private set; }

    [ObservableProperty]
    public partial string MineText { get; private set; }

    [ObservableProperty]
    public partial double Progress { get; private set; }

    [ObservableProperty]
    public partial bool HasGoal { get; private set; }

    public ObservableCollection<string> ByMachine { get; } = [];

    public IReadOnlyList<OptionViewModel> Sexes { get; }

    public ObservableCollection<ChallengeRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    public partial string Status { get; private set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        _challenge = _selection.Current;
        if (_challenge is null)
        {
            await _navigator.GoToAsync("..");
            return;
        }

        DateOnly today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime);
        Name = _challenge.Name;
        Description = _challenge.Description ?? string.Empty;
        PeriodText = ChallengeFormat.Period(_challenge, today);
        MachinesText = ChallengeFormat.Machines(_challenge);
        HasGoal = _challenge.Goal is > 0;
        await LoadStandingAsync(cancellationToken);
    }

    private void Choose(OptionViewModel chosen)
    {
        foreach (OptionViewModel option in Sexes)
        {
            option.IsSelected = ReferenceEquals(option, chosen);
        }

        _ = LoadStandingAsync(CancellationToken.None);
    }

    private async Task LoadStandingAsync(CancellationToken cancellationToken)
    {
        if (_challenge is null)
        {
            return;
        }

        Status = AppResources.RankingLoading;
        int sex = Sexes.First(option => option.IsSelected).Value;
        (CloudChallengeStanding? standing, CloudProblem problem) = await _challenges.StandingAsync(
            _challenge, new CloudRankingFilter(sex switch { 1 => "female", 2 => "male", _ => null }, Ages.Selected), cancellationToken);
        Ages.Use(standing?.AgeGroups);
        Rows.Clear();
        ByMachine.Clear();
        if (standing is null)
        {
            Status = problem == CloudProblem.Unreachable ? AppResources.RankingOffline : AppResources.RankingUnavailable;
            return;
        }

        string mine = ChallengeFormat.Total(standing.MyTotal, _challenge.Metric);
        MineText = _challenge.Goal is long goal ? Localized.Format(AppResources.ChallengeOfGoal, mine, ChallengeFormat.Total(goal, _challenge.Metric)) : mine;
        Progress = _challenge.Goal is long target && target > 0 ? Math.Clamp((double)standing.MyTotal / target, 0, 1) : 0;
        foreach ((MachineType machine, long total) in standing.MyByMachine)
        {
            string name = machine switch { MachineType.RowErg => AppResources.ActivityRow, MachineType.SkiErg => AppResources.ActivitySki, _ => AppResources.ActivityBike };
            ByMachine.Add($"{name}: {ChallengeFormat.Total(total, _challenge.Metric)}");
        }

        Guid? me = (await _cloud.CurrentAsync(cancellationToken))?.Account?.UserId;
        foreach (CloudChallengeRow row in standing.Rows)
        {
            Rows.Add(new ChallengeRowViewModel(row, row.UserId == me, _challenge.Metric));
        }

        Status = standing.Hidden ? AppResources.ChallengeRankingHidden
            : Rows.Count == 0 ? AppResources.ChallengeNobodyYet : string.Empty;
    }
}

public sealed class ChallengeRowViewModel(CloudChallengeRow row, bool isMine, CloudChallengeMetric metric)
{
    /// <summary>A dash while the ranking is hidden (position 0).</summary>
    public string Position { get; } = row.Position > 0 ? row.Position.ToString(CultureInfo.CurrentCulture) : "–";

    public string Name { get; } = row.DisplayName;

    public string Total { get; } = ChallengeFormat.Total(row.Total, metric);

    public bool IsMine { get; } = isMine;
}

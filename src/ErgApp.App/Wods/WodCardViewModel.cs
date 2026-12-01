using System.Globalization;

using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Wods;

/// <summary>One WOD in a list: what it is, until when it counts, and its rule for attempts.</summary>
public sealed partial class WodCardViewModel
{
    private readonly Func<CloudWod, Task> _open;

    public WodCardViewModel(CloudWod wod, DateTimeOffset now, Func<CloudWod, Task> open)
    {
        ArgumentNullException.ThrowIfNull(wod);
        Wod = wod;
        _open = open;
        KindText = wod.Kind == CloudWodKind.Daily ? AppResources.WodDaily : AppResources.WodExtra;
        ClosesText = WodFormat.Closes(wod.ClosesAt, now);
        AttemptsText = wod.Attempts == CloudWodAttempts.First ? AppResources.WodAttemptsFirst : AppResources.WodAttemptsBest;
        Summary = wod.Plan is null ? AppResources.WodCannotRun : string.Join(" → ", wod.Plan.OneRound.Select(planned => Workout.WorkoutFormat.Segment(planned.Segment)));
    }

    public CloudWod Wod { get; }

    public string Title => Wod.Title;

    public bool IsDaily => Wod.Kind == CloudWodKind.Daily;

    public string KindText { get; }

    public string ClosesText { get; }

    public string AttemptsText { get; }

    public string Summary { get; }

    [RelayCommand]
    private Task OpenAsync() => _open(Wod);
}

/// <summary>How WOD times are said.</summary>
public static class WodFormat
{
    public static string Closes(DateTimeOffset closesAt, DateTimeOffset now)
    {
        DateTime local = closesAt.ToLocalTime().DateTime;
        DateTime today = now.ToLocalTime().Date;
        string time = local.ToString("HH:mm", CultureInfo.CurrentCulture);
        if (closesAt - now < TimeSpan.FromHours(2) && closesAt > now)
        {
            TimeSpan left = closesAt - now;
            return Localized.Format(AppResources.WodClosesIn, left.Hours > 0 ? $"{left.Hours} h {left.Minutes} min" : $"{left.Minutes} min");
        }

        // A window that ends at midnight is the whole day: "until 23:59" reads better than "until 00:00 tomorrow".
        if (local.TimeOfDay == TimeSpan.Zero)
        {
            local = local.AddMinutes(-1);
            time = "23:59";
        }

        return local.Date == today
            ? Localized.Format(AppResources.WodClosesToday, time)
            : Localized.Format(AppResources.WodClosesOn, local.ToString("ddd d", CultureInfo.CurrentCulture), time);
    }
}

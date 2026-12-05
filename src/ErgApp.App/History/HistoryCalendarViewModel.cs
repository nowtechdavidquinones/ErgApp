using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.Application.CompletedWorkouts;

namespace ErgApp.App.History;

/// <summary>
/// The history's calendar: folded to this week by default, so the workouts come first; opened, one month at a time, back to the first month with a workout, with the days trained
/// filled in. Tapping one of those days narrows the list to it; tapping it again, or clearing, shows everything.
/// </summary>
public sealed partial class HistoryCalendarViewModel(TimeProvider timeProvider) : ObservableObject
{
    private readonly HashSet<DateOnly> _active = [];
    private DateOnly _month;

    /// <summary>The month's days, Monday first, with blanks before the 1st.</summary>
    public ObservableCollection<CalendarDayViewModel> Days { get; } = [];

    /// <summary>The seven days of the week folded calendar shows: this week, or the chosen day's.</summary>
    public ObservableCollection<CalendarDayViewModel> Week { get; } = [];

    /// <summary>The whole month is open (with its arrows); folded, only the week shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsWeek), nameof(FoldRotation))]
    public partial bool ShowsMonth { get; private set; }

    public bool ShowsWeek => !ShowsMonth;

    /// <summary>The "›" of the fold button turned to point down (folded) or up (open).</summary>
    public double FoldRotation => ShowsMonth ? -90 : 90;

    /// <summary>The initials of the week, Monday first, in the app's language.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> WeekDays { get; private set; } = [];

    [ObservableProperty]
    public partial string MonthText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string StatsText { get; private set; } = string.Empty;

    /// <summary>The day the list is narrowed to, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChosenDay))]
    public partial DateOnly? ChosenDay { get; private set; }

    [ObservableProperty]
    public partial string ChosenText { get; private set; } = string.Empty;

    public bool HasChosenDay => ChosenDay is not null;

    /// <summary>The day chosen changed: the list has to follow.</summary>
    public event EventHandler? ChosenDayChanged;

    private DateOnly Today => DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);

    /// <summary>The days trained, from when each workout started. The month shown stays, the first time it is this one.</summary>
    public void Show(IEnumerable<DateTimeOffset> startedAt)
    {
        ArgumentNullException.ThrowIfNull(startedAt);
        _active.Clear();
        _active.UnionWith(startedAt.Select(DayOf));
        if (_month == default)
        {
            _month = FirstOfMonth(Today);
        }

        if (ChosenDay is DateOnly chosen && !_active.Contains(chosen))
        {
            ChooseDay(null);
        }

        Draw();
    }

    /// <summary>Whether a workout that started then belongs in the list: every one, or only the chosen day's.</summary>
    public bool Includes(DateTimeOffset startedAt) => ChosenDay is not DateOnly chosen || DayOf(startedAt) == chosen;

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void PreviousMonth()
    {
        _month = _month.AddMonths(-1);
        Draw();
    }

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private void NextMonth()
    {
        _month = _month.AddMonths(1);
        Draw();
    }

    [RelayCommand]
    private void ClearDay() => ChooseDay(null);

    /// <summary>Opens the month, or folds back to the week (of the chosen day, when there is one).</summary>
    [RelayCommand]
    private void ToggleMonth()
    {
        ShowsMonth = !ShowsMonth;
        if (!ShowsMonth)
        {
            _month = FirstOfMonth(ChosenDay ?? Today);
        }

        Draw();
    }

    private bool CanGoBack() => _active.Count > 0 && FirstOfMonth(_active.Min()) < _month;

    private bool CanGoForward() => _month < FirstOfMonth(Today);

    /// <summary>A day tapped: the list narrows to it, or shows everything again when it was already the one.</summary>
    private void Toggle(CalendarDayViewModel day) => ChooseDay(day.Date == ChosenDay ? null : day.Date);

    private void ChooseDay(DateOnly? day)
    {
        ChosenDay = day;
        ChosenText = day is DateOnly chosen ? Localized.Format(AppResources.HistoryDayFilter, DayText(chosen)) : string.Empty;
        foreach (CalendarDayViewModel shown in Days.Concat(Week))
        {
            shown.IsSelected = shown.Date is not null && shown.Date == day;
        }

        ChosenDayChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Draw()
    {
        CultureInfo culture = CultureInfo.CurrentCulture;
        DateOnly today = Today;
        WeekDays = [.. Enumerable.Range(1, 7).Select(day => culture.DateTimeFormat.ShortestDayNames[day % 7])];
        Days.Clear();
        int blanks = ((int)_month.DayOfWeek + 6) % 7;
        for (int blank = 0; blank < blanks; blank++)
        {
            Days.Add(new CalendarDayViewModel(null, string.Empty, false, false, Toggle));
        }

        for (DateOnly day = _month; day.Month == _month.Month; day = day.AddDays(1))
        {
            Days.Add(new CalendarDayViewModel(day, day.Day.ToString(culture), _active.Contains(day), day == today, Toggle) { IsSelected = day == ChosenDay });
        }

        Week.Clear();
        DateOnly weekDay = ChosenDay ?? today;
        DateOnly monday = weekDay.AddDays(-(((int)weekDay.DayOfWeek + 6) % 7));
        for (DateOnly day = monday; day < monday.AddDays(7); day = day.AddDays(1))
        {
            Week.Add(new CalendarDayViewModel(day, day.Day.ToString(culture), _active.Contains(day), day == today, Toggle) { IsSelected = day == ChosenDay });
        }

        int trained = _active.Count(day => day.Year == _month.Year && day.Month == _month.Month);
        MonthText = _month.ToString("MMMM yyyy", culture).ToUpper(culture);
        StatsText = _month == FirstOfMonth(today)
            ? Localized.Format(AppResources.HistoryMonthStats, trained, HistoryInsights.Streak(_active, today))
            : Localized.Format(AppResources.HistoryMonthDays, trained);
        PreviousMonthCommand.NotifyCanExecuteChanged();
        NextMonthCommand.NotifyCanExecuteChanged();
    }

    private string DayText(DateOnly day)
        => day.ToString(day.Year == Today.Year ? "M" : "D", CultureInfo.CurrentCulture);

    private DateOnly DayOf(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, timeProvider.LocalTimeZone).DateTime);

    private static DateOnly FirstOfMonth(DateOnly day) => new(day.Year, day.Month, 1);
}

/// <summary>A day in the calendar: blank before the 1st, filled when there was a workout, and choosable then.</summary>
public sealed partial class CalendarDayViewModel(DateOnly? date, string number, bool isActive, bool isToday, Action<CalendarDayViewModel> choose) : ObservableObject
{
    public DateOnly? Date { get; } = date;

    public string Number { get; } = number;

    public bool IsActive { get; } = isActive;

    public bool IsToday { get; } = isToday;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [RelayCommand(CanExecute = nameof(IsActive))]
    private void Choose() => choose(this);
}

using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Admin;
using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Application.Cloud;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.Plans;

/// <summary>
/// One plan, week by week: the athlete joins it this Monday or the next (or moves their start), leaves it, and starts
/// any of its sessions. The week they are in comes first and marked.
/// </summary>
public sealed partial class TrainingPlanViewModel : ObservableObject
{
    private readonly TrainingPlans _plans;
    private readonly TrainingPlanSelection _selection;
    private readonly WorkoutViewModel _session;
    private readonly INavigator _navigator;
    private readonly IDialogs _dialogs;
    private readonly TimeProvider _timeProvider;
    private CloudTrainingPlan? _plan;

    public TrainingPlanViewModel(TrainingPlans plans, TrainingPlanSelection selection, WorkoutViewModel session, INavigator navigator, IDialogs dialogs, TimeProvider timeProvider)
    {
        _plans = plans;
        _selection = selection;
        _session = session;
        _navigator = navigator;
        _dialogs = dialogs;
        _timeProvider = timeProvider;
        Name = selection.Name;
        Description = MineText = Status = Facts = string.Empty;
    }

    [ObservableProperty]
    public partial string Name { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDescription))]
    public partial string Description { get; private set; }

    public bool HasDescription => Description.Length > 0;

    [ObservableProperty]
    public partial string Facts { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotMine))]
    [NotifyCanExecuteChangedFor(nameof(LeaveCommand))]
    public partial bool IsMine { get; private set; }

    public bool IsNotMine => !IsMine && _plan is not null;

    [ObservableProperty]
    public partial string MineText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string Status { get; private set; }

    public bool HasStatus => Status.Length > 0;

    public ObservableCollection<PlanWeekViewModel> Weeks { get; } = [];

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Status = string.Empty;
        if (_selection.PlanId is not Guid planId || await _plans.ActiveBoxAsync(cancellationToken) is not Guid boxId)
        {
            Status = AppResources.PlansNoBox;
            return;
        }

        CloudReply<CloudTrainingPlan> reply = await _plans.GetAsync(boxId, planId, cancellationToken);
        if (reply.Value is CloudTrainingPlan plan)
        {
            Show(plan);
        }
        else
        {
            Status = AdminText.Of(reply);
        }
    }

    /// <summary>From this Monday or the next; following it already, the start moves.</summary>
    [RelayCommand]
    private async Task JoinAsync(CancellationToken cancellationToken)
    {
        if (_plan is null)
        {
            return;
        }

        DateOnly thisMonday = TrainingPlans.MondayOf(DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime));
        string now = Localized.Format(AppResources.PlanStartThisWeek, PlanFormat.Monday(thisMonday));
        string next = Localized.Format(AppResources.PlanStartNextWeek, PlanFormat.Monday(thisMonday.AddDays(7)));
        string? chosen = await _dialogs.ChooseAsync(AppResources.PlanWhenStart, AppResources.Cancel, [now, next]);
        if (chosen is null)
        {
            return;
        }

        CloudReply<CloudTrainingPlan> reply = await _plans.JoinAsync(_plan.Id, chosen == now ? thisMonday : thisMonday.AddDays(7), cancellationToken);
        if (reply.Value is CloudTrainingPlan plan)
        {
            Show(plan);
            Status = AppResources.PlanJoined;
        }
        else
        {
            Status = AdminText.Of(reply);
        }
    }

    [RelayCommand(CanExecute = nameof(IsMine))]
    private async Task LeaveAsync(CancellationToken cancellationToken)
    {
        if (_plan is null || !await _dialogs.ConfirmAsync(AppResources.PlanLeave, AppResources.PlanLeaveQuestion, AppResources.PlanLeave, AppResources.Cancel))
        {
            return;
        }

        CloudReply<bool> reply = await _plans.LeaveAsync(_plan.Id, cancellationToken);
        if (reply.Succeeded)
        {
            Show(_plan with { MyStart = null, MyWeek = null, Athletes = Math.Max(0, _plan.Athletes - 1) });
            Status = AppResources.PlanLeft;
        }
        else
        {
            Status = AdminText.Of(reply);
        }
    }

    private Task StartAsync(WorkoutPlan plan)
    {
        _session.StartFrom(plan);
        return _navigator.GoToAsync(Routes.Train);
    }

    private void Show(CloudTrainingPlan plan)
    {
        _plan = plan;
        Name = plan.Name;
        Description = plan.Description ?? string.Empty;
        Facts = string.Join(" · ", Localized.Count(AppResources.PlanWeeksCount, plan.Weeks), Localized.Count(AppResources.PlanSessionsCount, plan.Sessions.Count), Localized.Count(AppResources.PlanFollowersCount, plan.Athletes));
        IsMine = plan.MyStart is not null;
        OnPropertyChanged(nameof(IsNotMine));
        MineText = plan.MyStart is not DateOnly start ? string.Empty
            : plan.MyWeek is int now ? Localized.Format(AppResources.PlanStartedWeek, PlanFormat.Monday(start), now)
            : start > DateOnly.FromDateTime(_timeProvider.GetLocalNow().DateTime) ? Localized.Format(AppResources.PlanStartsOn, PlanFormat.Monday(start))
            : AppResources.PlanFinished;

        int today = ((int)_timeProvider.GetLocalNow().DayOfWeek + 6) % 7 + 1;
        Weeks.Clear();
        for (int week = 1; week <= plan.Weeks; week++)
        {
            bool current = plan.MyWeek == week;
            Weeks.Add(new PlanWeekViewModel(week, plan.Weeks, current, [.. plan.Sessions
                .Where(session => session.Week == week)
                .Select(session => new PlanSessionViewModel(session, StartAsync, current && session.Day == today))]));
        }
    }
}

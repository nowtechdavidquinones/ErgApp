using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Admin;
using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Plans;

/// <summary>The box's training plans: which the athlete follows (and the week they are in), and the rest to look at and join.</summary>
public sealed partial class TrainingPlansViewModel : ObservableObject
{
    private readonly TrainingPlans _plans;
    private readonly TrainingPlanSelection _selection;
    private readonly INavigator _navigator;

    public TrainingPlansViewModel(TrainingPlans plans, TrainingPlanSelection selection, INavigator navigator)
    {
        _plans = plans;
        _selection = selection;
        _navigator = navigator;
        Status = string.Empty;
    }

    public ObservableCollection<TrainingPlanRowViewModel> Plans { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string Status { get; private set; }

    public bool HasStatus => Status.Length > 0;

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Status = string.Empty;
        if (await _plans.ActiveBoxAsync(cancellationToken) is not Guid boxId)
        {
            Plans.Clear();
            IsEmpty = false;
            Status = AppResources.PlansNoBox;
            return;
        }

        CloudReply<IReadOnlyList<CloudTrainingPlanSummary>> reply = await _plans.ListAsync(boxId, cancellationToken);
        if (!reply.Succeeded)
        {
            Status = AdminText.Of(reply);
            return;
        }

        Plans.Clear();
        foreach (CloudTrainingPlanSummary plan in reply.Value!.OrderBy(plan => plan.MyStart is null).ThenBy(plan => plan.Name, StringComparer.CurrentCulture))
        {
            Plans.Add(new TrainingPlanRowViewModel(plan, OpenAsync));
        }

        IsEmpty = Plans.Count == 0;
    }

    private Task OpenAsync(CloudTrainingPlanSummary plan)
    {
        _selection.PlanId = plan.Id;
        _selection.Name = plan.Name;
        return _navigator.GoToAsync(Routes.TrainingPlan);
    }
}

/// <summary>A plan in the list: its name, how long, and whether the athlete follows it.</summary>
public sealed partial class TrainingPlanRowViewModel(CloudTrainingPlanSummary plan, Func<CloudTrainingPlanSummary, Task> open)
{
    public string Name => plan.Name;

    public string Facts { get; } = $"{Localized.Count(AppResources.PlanWeeksCount, plan.Weeks)} · {Localized.Count(AppResources.PlanSessionsCount, plan.Sessions)}";

    public bool IsMine => plan.MyStart is not null;

    /// <summary>«Lo sigues · semana 2», «Empiezas el lun 14 dic» or «Terminado».</summary>
    public string MineText { get; } = plan.MyStart is not DateOnly start ? string.Empty
        : plan.MyWeek is int week ? Localized.Format(AppResources.PlanFollowingWeek, week)
        : start > DateOnly.FromDateTime(DateTime.Today) ? Localized.Format(AppResources.PlanStartsOn, PlanFormat.Monday(start))
        : AppResources.PlanFinished;

    [RelayCommand]
    private Task OpenAsync() => open(plan);
}

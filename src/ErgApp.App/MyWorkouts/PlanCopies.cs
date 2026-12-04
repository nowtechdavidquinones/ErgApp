using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.SavedWorkouts;
using ErgApp.Domain.Workouts;

namespace ErgApp.App.MyWorkouts;

/// <summary>
/// A workout someone else made (a WOD, a contest, one done before) kept as the athlete's own in My workouts: the
/// athlete names it first, and cancelling keeps nothing. The copy is new; the original is never touched.
/// </summary>
public sealed class PlanCopies(WorkoutLibrary library, IDialogs dialogs)
{
    private const int MaximumNameLength = 60;

    /// <summary>
    /// The name it was saved under, or nothing when the athlete cancelled. A copy of somebody else's workout stays
    /// borrowed: it can be done and changed, never shared on.
    /// </summary>
    public async Task<string?> SaveAsMineAsync(WorkoutPlan plan, CancellationToken cancellationToken, bool borrowed = true)
    {
        ArgumentNullException.ThrowIfNull(plan);
        string? typed = await dialogs.PromptAsync(AppResources.SaveAsMineTitle, AppResources.SaveAsMineMessage, AppResources.Save, AppResources.Cancel, MaximumNameLength, plan.Name);
        if (typed is null)
        {
            return null;
        }

        string name = string.IsNullOrWhiteSpace(typed) ? plan.Name : typed.Trim();
        await library.SaveAsync(new WorkoutPlan(WorkoutPlanId.New(), name, plan.Blocks, plan.Scoring) { IsBorrowed = borrowed || plan.IsBorrowed }, cancellationToken);
        return name;
    }
}

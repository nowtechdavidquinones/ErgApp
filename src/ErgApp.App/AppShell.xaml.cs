using ErgApp.App.ErgTest;
using ErgApp.App.Navigation;
using ErgApp.App.Workout;

namespace ErgApp.App;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();
        Routing.RegisterRoute(Routes.Machines, typeof(WorkoutMachinesPage));
        Routing.RegisterRoute(Routes.Live, typeof(LiveWorkoutPage));
        Routing.RegisterRoute(Routes.Summary, typeof(WorkoutSummaryPage));
        Routing.RegisterRoute(Routes.ErgTest, typeof(ErgTestPage));
    }
}

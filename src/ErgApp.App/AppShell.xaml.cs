using ErgApp.App.Free;
using ErgApp.App.ManualEntry;
using ErgApp.App.Diagnostics;
using ErgApp.App.ErgTest;
using ErgApp.App.Navigation;
using ErgApp.App.Workout;

namespace ErgApp.App;

public partial class AppShell : Shell
{
    static AppShell()
    {
        Routing.RegisterRoute(Routes.Train, typeof(WorkoutEditorPage));
        Routing.RegisterRoute(Routes.Free, typeof(FreeWorkoutPage));
        Routing.RegisterRoute(Routes.Machines, typeof(WorkoutMachinesPage));
        Routing.RegisterRoute(Routes.Live, typeof(LiveWorkoutPage));
        Routing.RegisterRoute(Routes.Summary, typeof(WorkoutSummaryPage));
        Routing.RegisterRoute(Routes.ErgTest, typeof(ErgTestPage));
        Routing.RegisterRoute(Routes.Diagnostics, typeof(DiagnosticsPage));
        Routing.RegisterRoute(Routes.ManualResult, typeof(ManualResultPage));
        Routing.RegisterRoute(Routes.Account, typeof(Account.AccountPage));
        Routing.RegisterRoute(Routes.Wod, typeof(Wods.WodPage));
        Routing.RegisterRoute(Routes.Challenge, typeof(Challenges.ChallengePage));
    }

    public AppShell()
    {
        InitializeComponent();
    }
}

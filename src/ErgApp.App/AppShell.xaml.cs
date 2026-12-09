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
        Routing.RegisterRoute(Routes.YourData, typeof(Settings.YourDataPage));
        Routing.RegisterRoute(Routes.LiveFigures, typeof(Settings.LiveFiguresPage));
        Routing.RegisterRoute(Routes.Logbook, typeof(Logbook.LogbookPage));
        Routing.RegisterRoute(Routes.BoxData, typeof(Admin.BoxDataPage));
        Routing.RegisterRoute(Routes.HeartRateMonitor, typeof(Settings.HeartRateMonitorPage));
        Routing.RegisterRoute(Routes.Notices, typeof(Notices.NoticesPage));
        Routing.RegisterRoute(Routes.Free, typeof(FreeWorkoutPage));
        Routing.RegisterRoute(Routes.Machines, typeof(WorkoutMachinesPage));
        Routing.RegisterRoute(Routes.Live, typeof(LiveWorkoutPage));
        Routing.RegisterRoute(Routes.Summary, typeof(WorkoutSummaryPage));
        Routing.RegisterRoute(Routes.ErgTest, typeof(ErgTestPage));
        Routing.RegisterRoute(Routes.Diagnostics, typeof(DiagnosticsPage));
        Routing.RegisterRoute(Routes.ManualResult, typeof(ManualResultPage));
        Routing.RegisterRoute(Routes.PersonalBests, typeof(History.PersonalBestsPage));
        Routing.RegisterRoute(Routes.SameWorkout, typeof(History.SameWorkoutPage));
        Routing.RegisterRoute(Routes.Account, typeof(Account.AccountPage));
        Routing.RegisterRoute(Routes.AccountSecurity, typeof(Account.AccountSecurityPage));
        Routing.RegisterRoute(Routes.Wod, typeof(Wods.WodPage));
        Routing.RegisterRoute(Routes.Challenge, typeof(Challenges.ChallengePage));
        Routing.RegisterRoute(Routes.Contest, typeof(Contests.ContestPage));
        Routing.RegisterRoute(Routes.ContestEdit, typeof(Contests.ContestEditPage));
        Routing.RegisterRoute(Routes.Platform, typeof(Platform.PlatformPage));
        Routing.RegisterRoute(Routes.WodPlanner, typeof(Admin.WodPlannerPage));
        Routing.RegisterRoute(Routes.WodEdit, typeof(Admin.WodEditPage));
        Routing.RegisterRoute(Routes.ChallengesAdmin, typeof(Admin.ChallengesAdminPage));
        Routing.RegisterRoute(Routes.ChallengeEdit, typeof(Admin.ChallengeEditPage));
        Routing.RegisterRoute(Routes.AnnouncementsAdmin, typeof(Admin.AnnouncementsAdminPage));
        Routing.RegisterRoute(Routes.BoxStats, typeof(Admin.BoxStatsPage));
        Routing.RegisterRoute(Routes.AthleteHistory, typeof(Admin.AthleteHistoryPage));
        Routing.RegisterRoute(Routes.TrainingPlans, typeof(Plans.TrainingPlansPage));
        Routing.RegisterRoute(Routes.TrainingPlan, typeof(Plans.TrainingPlanPage));
        Routing.RegisterRoute(Routes.Review, typeof(Admin.ReviewPage));
        Routing.RegisterRoute(Routes.BoxResults, typeof(Admin.BoxResultsPage));
        Routing.RegisterRoute(Routes.GlobalEvents, typeof(Events.GlobalEventsPage));
        Routing.RegisterRoute(Routes.BackupSettings, typeof(Platform.BackupSettingsPage));
        Routing.RegisterRoute(Routes.Members, typeof(Admin.MembersPage));
        Routing.RegisterRoute(Routes.LiveControl, typeof(Admin.LiveControlPage));
    }

    /// <summary>The management tab is there for the box's coaches and managers and for platform admins, and follows the session.</summary>
    public AppShell(ManagementAccess management)
    {
        InitializeComponent();
        ManageTab.SetBinding(BaseShellItem.IsVisibleProperty, new Binding(nameof(ManagementAccess.IsShown), source: management));
    }
}

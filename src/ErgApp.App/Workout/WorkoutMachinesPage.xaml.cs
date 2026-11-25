namespace ErgApp.App.Workout;

public partial class WorkoutMachinesPage : ContentPage
{
    public WorkoutMachinesPage(WorkoutViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}

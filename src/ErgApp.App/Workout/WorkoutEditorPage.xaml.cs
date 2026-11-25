namespace ErgApp.App.Workout;

public partial class WorkoutEditorPage : ContentPage
{
    public WorkoutEditorPage(WorkoutViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}

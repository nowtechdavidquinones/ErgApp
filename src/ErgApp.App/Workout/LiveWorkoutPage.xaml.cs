namespace ErgApp.App.Workout;

public partial class LiveWorkoutPage : ContentPage
{
    private readonly WorkoutViewModel _viewModel;

    public LiveWorkoutPage(WorkoutViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override bool OnBackButtonPressed() => _viewModel.IsRunning || base.OnBackButtonPressed();
}

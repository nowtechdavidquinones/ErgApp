namespace ErgApp.App.Workout;

public partial class WorkoutSummaryPage : ContentPage
{
    private readonly WorkoutViewModel _viewModel;

    public WorkoutSummaryPage(WorkoutViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override bool OnBackButtonPressed()
    {
        _viewModel.FinishCommand.Execute(null);
        return true;
    }
}

namespace ErgApp.App.Workout;

public partial class WorkoutMachinesPage : ContentPage
{
    private readonly WorkoutViewModel _viewModel;

    public WorkoutMachinesPage(WorkoutViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.PrepareRunCommand.Execute(null);
    }
}

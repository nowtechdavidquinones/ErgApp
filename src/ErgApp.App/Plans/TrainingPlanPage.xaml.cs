namespace ErgApp.App.Plans;

public partial class TrainingPlanPage : ContentPage
{
    private readonly TrainingPlanViewModel _viewModel;

    public TrainingPlanPage(TrainingPlanViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.LoadCommand.Execute(null);
    }
}

namespace ErgApp.App.Plans;

public partial class TrainingPlansPage : ContentPage
{
    private readonly TrainingPlansViewModel _viewModel;

    public TrainingPlansPage(TrainingPlansViewModel viewModel)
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

namespace ErgApp.App.History;

public partial class SameWorkoutPage : ContentPage
{
    private readonly SameWorkoutViewModel _viewModel;

    public SameWorkoutPage(SameWorkoutViewModel viewModel)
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

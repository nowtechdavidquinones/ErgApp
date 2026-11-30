namespace ErgApp.App.MyWorkouts;

public partial class MyWorkoutsPage : ContentPage
{
    private readonly MyWorkoutsViewModel _viewModel;

    public MyWorkoutsPage(MyWorkoutsViewModel viewModel)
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

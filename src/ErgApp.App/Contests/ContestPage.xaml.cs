namespace ErgApp.App.Contests;

public partial class ContestPage : ContentPage
{
    private readonly ContestViewModel _viewModel;

    public ContestPage(ContestViewModel viewModel)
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

namespace ErgApp.App.Admin;

public partial class BoxResultsPage : ContentPage
{
    private readonly BoxResultsViewModel _viewModel;

    public BoxResultsPage(BoxResultsViewModel viewModel)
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

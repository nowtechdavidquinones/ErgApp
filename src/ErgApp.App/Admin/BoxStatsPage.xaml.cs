namespace ErgApp.App.Admin;

public partial class BoxStatsPage : ContentPage
{
    private readonly BoxStatsViewModel _viewModel;

    public BoxStatsPage(BoxStatsViewModel viewModel)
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

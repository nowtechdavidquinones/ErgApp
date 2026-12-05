namespace ErgApp.App.Admin;

public partial class AthleteHistoryPage : ContentPage
{
    private readonly AthleteHistoryViewModel _viewModel;

    public AthleteHistoryPage(AthleteHistoryViewModel viewModel)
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

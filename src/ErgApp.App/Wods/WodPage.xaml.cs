namespace ErgApp.App.Wods;

public partial class WodPage : ContentPage
{
    private readonly WodViewModel _viewModel;

    public WodPage(WodViewModel viewModel)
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

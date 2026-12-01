namespace ErgApp.App.Platform;

public partial class PlatformPage : ContentPage
{
    private readonly PlatformViewModel _viewModel;

    public PlatformPage(PlatformViewModel viewModel)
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

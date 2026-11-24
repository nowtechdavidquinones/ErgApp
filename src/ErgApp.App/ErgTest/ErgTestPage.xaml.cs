namespace ErgApp.App.ErgTest;

public partial class ErgTestPage : ContentPage
{
    private readonly ErgTestViewModel _viewModel;

    public ErgTestPage(ErgTestViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    protected override async void OnDisappearing()
    {
        base.OnDisappearing();
        await _viewModel.DisconnectAllAsync();
    }
}

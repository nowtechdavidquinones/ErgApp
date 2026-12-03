namespace ErgApp.App.Admin;

public partial class LiveControlPage : ContentPage
{
    private readonly LiveControlViewModel _viewModel;

    public LiveControlPage(LiveControlViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.LoadCommand.Execute(null);
        _viewModel.Watch();
    }

    protected override void OnDisappearing()
    {
        _viewModel.Stop();
        base.OnDisappearing();
    }
}

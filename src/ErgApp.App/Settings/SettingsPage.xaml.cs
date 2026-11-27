namespace ErgApp.App.Settings;

public partial class SettingsPage : ContentPage
{
    private readonly SettingsViewModel _viewModel;

    public SettingsPage(SettingsViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        BindingContext = viewModel;
    }

    /// <summary>Coming back from the phone's battery screen, the state may have changed.</summary>
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.RefreshBattery();
    }
}

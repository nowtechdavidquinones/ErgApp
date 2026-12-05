namespace ErgApp.App.Settings;

public partial class HeartRateMonitorPage : ContentPage
{
    public HeartRateMonitorPage(SettingsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}

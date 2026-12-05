namespace ErgApp.App.Settings;

public partial class YourDataPage : ContentPage
{
    public YourDataPage(SettingsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}

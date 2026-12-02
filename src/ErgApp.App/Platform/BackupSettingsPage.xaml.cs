namespace ErgApp.App.Platform;

public partial class BackupSettingsPage : ContentPage
{
    private readonly BackupSettingsViewModel _viewModel;

    public BackupSettingsPage(BackupSettingsViewModel viewModel)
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

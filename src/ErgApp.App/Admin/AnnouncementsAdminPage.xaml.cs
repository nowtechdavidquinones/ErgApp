namespace ErgApp.App.Admin;

public partial class AnnouncementsAdminPage : ContentPage
{
    private readonly AnnouncementsAdminViewModel _viewModel;

    public AnnouncementsAdminPage(AnnouncementsAdminViewModel viewModel)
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

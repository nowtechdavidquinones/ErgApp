namespace ErgApp.App.Notices;

public partial class NoticesPage : ContentPage
{
    private readonly NoticesViewModel _viewModel;

    public NoticesPage(NoticesViewModel viewModel)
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

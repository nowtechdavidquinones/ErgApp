namespace ErgApp.App.Admin;

public partial class WodEditPage : ContentPage
{
    private readonly WodEditViewModel _viewModel;

    public WodEditPage(WodEditViewModel viewModel)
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

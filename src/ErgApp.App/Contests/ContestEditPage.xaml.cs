namespace ErgApp.App.Contests;

public partial class ContestEditPage : ContentPage
{
    private readonly ContestEditViewModel _viewModel;

    public ContestEditPage(ContestEditViewModel viewModel)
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

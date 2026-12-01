namespace ErgApp.App.Admin;

public partial class WodPlannerPage : ContentPage
{
    private readonly WodPlannerViewModel _viewModel;

    public WodPlannerPage(WodPlannerViewModel viewModel)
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

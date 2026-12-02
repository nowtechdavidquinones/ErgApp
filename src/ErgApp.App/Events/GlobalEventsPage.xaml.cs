namespace ErgApp.App.Events;

public partial class GlobalEventsPage : ContentPage
{
    private readonly GlobalEventsViewModel _viewModel;

    public GlobalEventsPage(GlobalEventsViewModel viewModel)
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

namespace ErgApp.App.History;

public partial class PersonalBestsPage : ContentPage
{
    private readonly PersonalBestsViewModel _viewModel;

    public PersonalBestsPage(PersonalBestsViewModel viewModel)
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

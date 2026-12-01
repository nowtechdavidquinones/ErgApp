namespace ErgApp.App.Admin;

public partial class ChallengesAdminPage : ContentPage
{
    private readonly ChallengesAdminViewModel _viewModel;

    public ChallengesAdminPage(ChallengesAdminViewModel viewModel)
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

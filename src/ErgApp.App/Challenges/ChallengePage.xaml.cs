namespace ErgApp.App.Challenges;

public partial class ChallengePage : ContentPage
{
    private readonly ChallengeViewModel _viewModel;

    public ChallengePage(ChallengeViewModel viewModel)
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

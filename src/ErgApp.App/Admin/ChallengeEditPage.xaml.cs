namespace ErgApp.App.Admin;

public partial class ChallengeEditPage : ContentPage
{
    private readonly ChallengeEditViewModel _viewModel;

    public ChallengeEditPage(ChallengeEditViewModel viewModel)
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

namespace ErgApp.App.Account;

public partial class AccountSecurityPage : ContentPage
{
    private readonly AccountSecurityViewModel _viewModel;

    public AccountSecurityPage(AccountSecurityViewModel viewModel)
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

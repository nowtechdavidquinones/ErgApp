namespace ErgApp.App.Admin;

public partial class ReviewPage : ContentPage
{
    private readonly ReviewViewModel _viewModel;

    public ReviewPage(ReviewViewModel viewModel)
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

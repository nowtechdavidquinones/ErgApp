namespace ErgApp.App.Free;

public partial class FreeWorkoutPage : ContentPage
{
    private readonly FreeWorkoutViewModel _viewModel;

    public FreeWorkoutPage(FreeWorkoutViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.Open();
    }

    /// <summary>The system back button must not drop a workout that is still counting.</summary>
    protected override bool OnBackButtonPressed()
    {
        _viewModel.BackCommand.Execute(null);
        return true;
    }
}

namespace ErgApp.App.ManualEntry;

public partial class ManualResultPage : ContentPage
{
    public ManualResultPage(ManualResultViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}

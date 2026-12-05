namespace ErgApp.App.Settings;

public partial class LiveFiguresPage : ContentPage
{
    public LiveFiguresPage(LiveFiguresViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}

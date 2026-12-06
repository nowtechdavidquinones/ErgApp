namespace ErgApp.App.Logbook;

public partial class LogbookPage : ContentPage
{
    private readonly LogbookViewModel _viewModel;

    public LogbookPage(LogbookViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <summary>Also on coming back from the browser, where the athlete said yes (or no) to Concept2.</summary>
    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (Window is Window window)
        {
            window.Resumed += OnResumed;
        }

        _viewModel.LoadCommand.Execute(null);
    }

    protected override void OnDisappearing()
    {
        if (Window is Window window)
        {
            window.Resumed -= OnResumed;
        }

        base.OnDisappearing();
    }

    private void OnResumed(object? sender, EventArgs e) => _viewModel.LoadCommand.Execute(null);
}

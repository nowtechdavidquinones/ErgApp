using System.Windows.Input;

namespace ErgApp.App.Controls;

/// <summary>What a list shows before it has anything: a sign, what will be here, and the way to get it.</summary>
public partial class EmptyState : ContentView
{
    public static readonly BindableProperty SymbolProperty = BindableProperty.Create(nameof(Symbol), typeof(string), typeof(EmptyState), "○");

    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(EmptyState), string.Empty);

    public static readonly BindableProperty DetailProperty = BindableProperty.Create(nameof(Detail), typeof(string), typeof(EmptyState), string.Empty);

    public static readonly BindableProperty ActionTextProperty = BindableProperty.Create(nameof(ActionText), typeof(string), typeof(EmptyState), string.Empty, propertyChanged: OnActionChanged);

    public static readonly BindableProperty CommandProperty = BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(EmptyState), propertyChanged: OnActionChanged);

    public EmptyState()
    {
        InitializeComponent();
    }

    public string Symbol
    {
        get => (string)GetValue(SymbolProperty);
        set => SetValue(SymbolProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Detail
    {
        get => (string)GetValue(DetailProperty);
        set => SetValue(DetailProperty, value);
    }

    public string ActionText
    {
        get => (string)GetValue(ActionTextProperty);
        set => SetValue(ActionTextProperty, value);
    }

    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public bool HasAction => Command is not null && !string.IsNullOrEmpty(ActionText);

    private static void OnActionChanged(BindableObject state, object oldValue, object newValue) => ((EmptyState)state).OnPropertyChanged(nameof(HasAction));
}

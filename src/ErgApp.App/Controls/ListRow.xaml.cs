using System.Windows.Input;

namespace ErgApp.App.Controls;

/// <summary>A row of a list inside a card, which opens or chooses something when tapped.</summary>
public partial class ListRow : ContentView
{
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(nameof(Title), typeof(string), typeof(ListRow), string.Empty, propertyChanged: OnTextChanged);

    public static readonly BindableProperty DetailProperty = BindableProperty.Create(nameof(Detail), typeof(string), typeof(ListRow), string.Empty, propertyChanged: OnTextChanged);

    public static readonly BindableProperty ValueProperty = BindableProperty.Create(nameof(Value), typeof(string), typeof(ListRow), string.Empty, propertyChanged: OnTextChanged);

    public static readonly BindableProperty CommandProperty = BindableProperty.Create(nameof(Command), typeof(ICommand), typeof(ListRow), propertyChanged: (row, _, _) => ((ListRow)row).OnPropertyChanged(nameof(OpensSomething)));

    public static readonly BindableProperty CommandParameterProperty = BindableProperty.Create(nameof(CommandParameter), typeof(object), typeof(ListRow));

    public static readonly BindableProperty ShowsChevronProperty = BindableProperty.Create(nameof(ShowsChevron), typeof(bool), typeof(ListRow), true, propertyChanged: (row, _, _) => ((ListRow)row).OnPropertyChanged(nameof(OpensSomething)));

    public ListRow()
    {
        InitializeComponent();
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

    public string Value
    {
        get => (string)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public object? CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    /// <summary>False for a row that chooses in place (a list of options) rather than opening a screen.</summary>
    public bool ShowsChevron
    {
        get => (bool)GetValue(ShowsChevronProperty);
        set => SetValue(ShowsChevronProperty, value);
    }

    public bool HasDetail => !string.IsNullOrEmpty(Detail);

    public bool OpensSomething => ShowsChevron && Command is not null;

    /// <summary>What a screen reader says: the title, then the value.</summary>
    public string Description => string.IsNullOrEmpty(Value) ? Title : $"{Title}, {Value}";

    private static void OnTextChanged(BindableObject bindable, object oldValue, object newValue)
    {
        ListRow row = (ListRow)bindable;
        row.OnPropertyChanged(nameof(HasDetail));
        row.OnPropertyChanged(nameof(Description));
    }
}

using System.Collections.ObjectModel;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout.Editor;

namespace ErgApp.App.Wods;

/// <summary>
/// The age filter of a ranking: «all ages» and the box's own age groups, as the server says them with each ranking
/// (Concept2's unless the box chose others). The choice is kept by its code when the groups come again.
/// </summary>
public sealed class AgeFilter(Action changed)
{
    private IReadOnlyList<string> _codes = [];

    public ObservableCollection<OptionViewModel> Options { get; } = [];

    /// <summary>The code of the chosen group; empty for all ages.</summary>
    public string? Selected { get; private set; }

    /// <summary>The box's groups from the latest ranking; nothing changes when they are the same.</summary>
    public void Use(IReadOnlyList<string>? codes)
    {
        IReadOnlyList<string> groups = codes ?? [];
        if (groups.SequenceEqual(_codes))
        {
            return;
        }

        _codes = groups;
        if (Selected is not null && !groups.Contains(Selected))
        {
            Selected = null;
        }

        Options.Clear();
        if (groups.Count == 0)
        {
            return;
        }

        Options.Add(new OptionViewModel(() => AppResources.RankingAllAges, -1, Choose) { IsSelected = Selected is null });
        for (int index = 0; index < groups.Count; index++)
        {
            string code = groups[index];
            Options.Add(new OptionViewModel(() => LabelOf(code), index, Choose) { IsSelected = code == Selected });
        }
    }

    /// <summary>«u19» reads «&lt;19»; the others read as they are («30-39», «70+»).</summary>
    public static string LabelOf(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        return code.StartsWith('u') ? $"<{code[1..]}" : code;
    }

    private void Choose(OptionViewModel chosen)
    {
        foreach (OptionViewModel option in Options)
        {
            option.IsSelected = ReferenceEquals(option, chosen);
        }

        Selected = chosen.Value >= 0 ? _codes[chosen.Value] : null;
        changed();
    }
}

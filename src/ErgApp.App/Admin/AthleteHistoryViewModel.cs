using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Application.Cloud;

using BoxAdminService = ErgApp.Application.Cloud.BoxAdmin;

namespace ErgApp.App.Admin;

/// <summary>One athlete's history in the box for a coach: what they shared with it, newest first, fifty at a time.</summary>
public sealed partial class AthleteHistoryViewModel : ObservableObject
{
    private readonly BoxAdminService _admin;
    private readonly AdminSelection _selection;
    private DateTimeOffset? _next;

    public AthleteHistoryViewModel(BoxAdminService admin, AdminSelection selection)
    {
        _admin = admin;
        _selection = selection;
        Name = Status = string.Empty;
    }

    [ObservableProperty]
    public partial string Name { get; private set; }

    public ObservableCollection<AthleteResultViewModel> Results { get; } = [];

    [ObservableProperty]
    public partial bool HasMore { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string Status { get; private set; }

    public bool HasStatus => Status.Length > 0;

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (_selection.Athlete is not (Guid athleteId, string name))
        {
            return;
        }

        Name = name;
        Results.Clear();
        _next = null;
        await PageAsync(athleteId, cancellationToken);
        IsEmpty = Results.Count == 0 && Status.Length == 0;
    }

    [RelayCommand]
    private Task MoreAsync(CancellationToken cancellationToken)
        => _selection.Athlete is (Guid athleteId, _) && _next is not null ? PageAsync(athleteId, cancellationToken) : Task.CompletedTask;

    private async Task PageAsync(Guid athleteId, CancellationToken cancellationToken)
    {
        Guid boxId = _selection.BoxId;
        DateTimeOffset? before = _next;
        CloudReply<CloudBoxResultsPage> page = await _admin.RunAsync((api, server, token, call) => api.BoxResultsAsync(server, token, boxId, before, call, athleteId), cancellationToken);
        foreach (CloudBoxResult result in page.Value?.Items ?? [])
        {
            Results.Add(new AthleteResultViewModel(result));
        }

        _next = page.Value?.Next;
        HasMore = _next is not null;
        Status = page.Succeeded ? string.Empty : AdminText.Of(page);
    }
}

/// <summary>A result in an athlete's history: what, when, its time and metres.</summary>
public sealed class AthleteResultViewModel(CloudBoxResult result)
{
    public string Name { get; } = result.Name;

    public string When { get; } = result.StartedAt.ToLocalTime().ToString("ddd d MMM · HH:mm", CultureInfo.CurrentCulture);

    public string Figures { get; } = $"{WorkoutFormat.Time(result.TotalTime)} · {result.TotalMeters.ToString("N0", CultureInfo.CurrentCulture)} m";

    public bool IsArchived { get; } = result.IsArchived;
}

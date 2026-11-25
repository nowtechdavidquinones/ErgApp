using System.Collections.ObjectModel;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.Infrastructure.Diagnostics;

namespace ErgApp.App.Diagnostics;

public sealed partial class DiagnosticsViewModel(DiagnosticLog log, IShare share, IFileSystem fileSystem) : ObservableObject
{
    public ObservableCollection<string> Lines { get; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; } = true;

    [RelayCommand]
    private void Refresh()
    {
        Lines.Clear();
        foreach (string line in log.RecentLines())
        {
            Lines.Add(line);
        }

        IsEmpty = Lines.Count == 0;
    }

    [RelayCommand]
    private async Task ShareAsync()
    {
        string path = log.Export(fileSystem.CacheDirectory);
        await share.RequestAsync(new ShareFileRequest
        {
            Title = AppResources.DiagnosticsShareTitle,
            File = new ShareFile(path, "text/plain"),
        });
    }

    [RelayCommand]
    private void Clear()
    {
        log.Clear();
        Refresh();
    }
}

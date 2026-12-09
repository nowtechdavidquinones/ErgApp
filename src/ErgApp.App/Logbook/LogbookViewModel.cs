using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.Application.Cloud;

namespace ErgApp.App.Logbook;

/// <summary>
/// The athlete's Concept2 Logbook: connecting it (in the browser, on Concept2's own page), whether workouts go up by
/// themselves, how many went, and disconnecting. Coming back from the browser, the page reads the state again.
/// </summary>
public sealed partial class LogbookViewModel : ObservableObject
{
    private readonly Concept2Logbook _logbook;
    private readonly IBrowser _browser;
    private readonly IDialogs _dialogs;
    private bool _showing;

    public LogbookViewModel(Concept2Logbook logbook, IBrowser browser, IDialogs dialogs)
    {
        _logbook = logbook;
        _browser = browser;
        _dialogs = dialogs;
        Status = UserText = CountsText = string.Empty;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotConnected))]
    public partial bool IsConnected { get; private set; }

    public bool IsNotConnected => IsAvailable && !IsConnected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotConnected))]
    public partial bool IsAvailable { get; private set; }

    [ObservableProperty]
    public partial bool NeedsReconnect { get; private set; }

    [ObservableProperty]
    public partial string UserText { get; private set; }

    [ObservableProperty]
    public partial string CountsText { get; private set; }

    [ObservableProperty]
    public partial bool UploadsAutomatically { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    public partial string Status { get; private set; }

    public bool HasStatus => Status.Length > 0;

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        CloudReply<CloudConcept2Status> reply = await _logbook.StatusAsync(cancellationToken);
        if (reply.Value is CloudConcept2Status status)
        {
            Show(status);
            Status = status.Available ? string.Empty : AppResources.LogbookUnavailable;
        }
        else
        {
            Status = LogbookText.Of(reply);
        }
    }

    [RelayCommand]
    private async Task ConnectAsync(CancellationToken cancellationToken)
    {
        CloudReply<Uri> reply = await _logbook.ConnectAsync(TimeZoneInfo.Local.Id, cancellationToken);
        if (reply.Value is not Uri page)
        {
            Status = LogbookText.Of(reply);
            return;
        }

        Status = AppResources.LogbookInBrowser;
        await _browser.OpenAsync(page, BrowserLaunchMode.SystemPreferred);
    }

    [RelayCommand]
    private async Task DisconnectAsync(CancellationToken cancellationToken)
    {
        if (!await _dialogs.ConfirmAsync(AppResources.LogbookDisconnect, AppResources.LogbookDisconnectQuestion, AppResources.LogbookDisconnect, AppResources.Cancel))
        {
            return;
        }

        CloudReply<bool> reply = await _logbook.DisconnectAsync(cancellationToken);
        Status = reply.Succeeded ? AppResources.LogbookDisconnected : LogbookText.Of(reply);
        await LoadAsync(cancellationToken);
    }

    partial void OnUploadsAutomaticallyChanged(bool value)
    {
        if (!_showing)
        {
            _ = ChooseAsync(value);
        }
    }

    private async Task ChooseAsync(bool automatic)
    {
        CloudReply<CloudConcept2Status> reply = await _logbook.ChooseAsync(automatic, CancellationToken.None);
        if (reply.Value is CloudConcept2Status status)
        {
            Show(status);
        }
        else
        {
            Status = LogbookText.Of(reply);
        }
    }

    private void Show(CloudConcept2Status status)
    {
        _showing = true;
        IsAvailable = status.Available;
        IsConnected = status.Connected;
        NeedsReconnect = status.NeedsReconnect;
        UploadsAutomatically = status.UploadsAutomatically;
        UserText = status.Username is string name ? Localized.Format(AppResources.LogbookConnectedAs, name) : AppResources.LogbookConnected;
        CountsText = Localized.Format(AppResources.LogbookCounts, status.Uploaded, status.Pending, status.NotUploaded);
        _showing = false;
    }
}

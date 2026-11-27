using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout.Editor;
using ErgApp.Application.CompletedWorkouts;
using ErgApp.Domain.Machines;
using ErgApp.Domain.Measures;

using Microsoft.Extensions.Logging;

namespace ErgApp.App.ManualEntry;

/// <summary>A result copied from the monitor's screen when Bluetooth failed, with a photo of the screen as proof.</summary>
public sealed partial class ManualResultViewModel : ObservableObject
{
    private const string PhotosFolder = "photos";
    private static readonly string[] s_timeFormats = [@"m\:ss", @"mm\:ss", @"h\:mm\:ss", @"m\:ss\.f", @"mm\:ss\.f", @"h\:mm\:ss\.f"];

    private readonly AddManualResult _addManualResult;
    private readonly IMediaPicker _mediaPicker;
    private readonly IFileSystem _fileSystem;
    private readonly INavigator _navigator;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ManualResultViewModel> _logger;
    private MachineType _machine = MachineType.RowErg;

    public ManualResultViewModel(AddManualResult addManualResult, IMediaPicker mediaPicker, IFileSystem fileSystem, INavigator navigator, TimeProvider timeProvider, ILogger<ManualResultViewModel> logger)
    {
        _addManualResult = addManualResult;
        _mediaPicker = mediaPicker;
        _fileSystem = fileSystem;
        _navigator = navigator;
        _timeProvider = timeProvider;
        _logger = logger;
        Machines =
        [
            new(() => AppResources.ActivityRow, (int)MachineType.RowErg, Choose),
            new(() => AppResources.ActivitySki, (int)MachineType.SkiErg, Choose),
            new(() => AppResources.ActivityBike, (int)MachineType.BikeErg, Choose),
        ];
        Machines[0].IsSelected = true;
        MetersText = string.Empty;
        TimeText = string.Empty;
        CaloriesText = string.Empty;
        StrokeRateText = string.Empty;
        Problem = string.Empty;
    }

    public IReadOnlyList<OptionViewModel> Machines { get; }

    [ObservableProperty]
    public partial string MetersText { get; set; }

    [ObservableProperty]
    public partial string TimeText { get; set; }

    [ObservableProperty]
    public partial string CaloriesText { get; set; }

    [ObservableProperty]
    public partial string StrokeRateText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPhoto))]
    public partial string? PhotoPath { get; private set; }

    public bool HasPhoto => PhotoPath is not null;

    [ObservableProperty]
    public partial string Problem { get; private set; }

    public void Reset()
    {
        Choose(Machines[0]);
        MetersText = string.Empty;
        TimeText = string.Empty;
        CaloriesText = string.Empty;
        StrokeRateText = string.Empty;
        PhotoPath = null;
        Problem = string.Empty;
    }

    [RelayCommand]
    private Task TakePhotoAsync() => KeepPhotoAsync(() => _mediaPicker.CapturePhotoAsync());

    [RelayCommand]
    private Task PickPhotoAsync() => KeepPhotoAsync(() => _mediaPicker.PickPhotoAsync());

    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        if (!int.TryParse(MetersText.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int meters) || meters <= 0)
        {
            Problem = AppResources.ProblemMeters;
            return;
        }

        if (!TimeSpan.TryParseExact(TimeText.Trim().Replace(',', '.'), s_timeFormats, CultureInfo.InvariantCulture, out TimeSpan time) || time <= TimeSpan.Zero)
        {
            Problem = AppResources.ProblemManualTime;
            return;
        }

        int calories = ReadOptional(CaloriesText);
        int strokeRate = ReadOptional(StrokeRateText);
        string? photo = PhotoPath is null ? null : Path.GetFileName(PhotoPath);
        ManualResult result = new(_machine, Distance.FromMeters(meters), time, _timeProvider.GetLocalNow(), calories, strokeRate, PhotoFileName: photo);
        await _addManualResult.ExecuteAsync(result, AppResources.ManualResultName, cancellationToken);
        Reset();
        await _navigator.GoToAsync("..");
    }

    [RelayCommand]
    private Task CancelAsync()
    {
        Reset();
        return _navigator.GoToAsync("..");
    }

    /// <summary>The full path of a stored photo, from the name kept with the workout.</summary>
    public static string PhotoPathOf(IFileSystem fileSystem, string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        return Path.Combine(fileSystem.AppDataDirectory, PhotosFolder, fileName);
    }

    private async Task KeepPhotoAsync(Func<Task<FileResult?>> takePhoto)
    {
        try
        {
            FileResult? photo = await takePhoto();
            if (photo is null)
            {
                return;
            }

            string path = PhotoPathOf(_fileSystem, $"{Guid.NewGuid():N}{Path.GetExtension(photo.FileName)}");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using Stream source = await photo.OpenReadAsync();
            await using FileStream target = File.Create(path);
            await source.CopyToAsync(target);
            PhotoPath = path;
            Problem = string.Empty;
        }
        catch (Exception exception) when (exception is FeatureNotSupportedException or PermissionException or IOException or UnauthorizedAccessException)
        {
            LogPhotoFailed(_logger, exception);
            Problem = AppResources.ProblemPhoto;
        }
    }

    private static int ReadOptional(string text)
    {
        return int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out int value) && value > 0 ? value : 0;
    }

    private void Choose(OptionViewModel option)
    {
        foreach (OptionViewModel machine in Machines)
        {
            machine.IsSelected = ReferenceEquals(machine, option);
        }

        _machine = (MachineType)option.Value;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The photo of the monitor could not be taken or kept.")]
    private static partial void LogPhotoFailed(ILogger logger, Exception exception);
}

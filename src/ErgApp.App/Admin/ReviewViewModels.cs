using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Application.Cloud;

using BoxAdminService = ErgApp.Application.Cloud.BoxAdmin;

namespace ErgApp.App.Admin;

/// <summary>
/// Results typed in by hand that wait for a coach: with their photo, approved or rejected with a note. A coach's own
/// result is shown but never decided here: another coach of the box reviews it.
/// </summary>
public sealed partial class ReviewViewModel : ObservableObject
{
    private readonly BoxAdminService _admin;
    private readonly AdminSelection _selection;
    private readonly IFileSystem _fileSystem;

    public ReviewViewModel(BoxAdminService admin, AdminSelection selection, IFileSystem fileSystem)
    {
        _admin = admin;
        _selection = selection;
        _fileSystem = fileSystem;
        Status = string.Empty;
    }

    public ObservableCollection<PendingResultViewModel> Results { get; } = [];

    /// <summary>Results read from the monitor that looked wrong: the coach says they are fine or takes them out of the rankings.</summary>
    public ObservableCollection<FlaggedResultViewModel> Flagged { get; } = [];

    [ObservableProperty]
    public partial bool HasFlagged { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNothingPending), nameof(ShowsStatus))]
    public partial string Status { get; private set; }

    /// <summary>All reviewed: the page shows its calm empty state instead of a line of text.</summary>
    public bool IsNothingPending => Status == AppResources.AdminNothingPending;

    public bool ShowsStatus => Status.Length > 0 && !IsNothingPending;

    [RelayCommand]
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        CloudBox? box = await _admin.MyBoxAsync(cancellationToken);
        if (box is null || !box.IsCoach)
        {
            Status = AppResources.AdminNoRole;
            return;
        }

        _selection.BoxId = box.BoxId;
        Guid? me = await _admin.MeAsync(cancellationToken);
        CloudReply<IReadOnlyList<CloudPendingResult>> pending = await _admin.RunAsync((api, server, token, call) => api.PendingAsync(server, token, box.BoxId, call), cancellationToken);
        Results.Clear();
        foreach (CloudPendingResult result in (pending.Value ?? []).OrderBy(result => result.StartedAt))
        {
            Results.Add(new PendingResultViewModel(result, result.UserId == me, this));
        }

        Status = pending.Succeeded ? (Results.Count == 0 ? AppResources.AdminNothingPending : string.Empty) : AdminText.Of(pending);

        CloudReply<IReadOnlyList<CloudFlaggedResult>> flagged = await _admin.RunAsync((api, server, token, call) => api.FlaggedAsync(server, token, box.BoxId, call), cancellationToken);
        Flagged.Clear();
        foreach (CloudFlaggedResult result in (flagged.Value ?? []).OrderBy(result => result.StartedAt))
        {
            Flagged.Add(new FlaggedResultViewModel(result, result.UserId == me, this));
        }

        HasFlagged = Flagged.Count > 0;
    }

    internal async Task<string?> JudgeAsync(FlaggedResultViewModel row, bool valid, string? note, CancellationToken cancellationToken)
    {
        Guid boxId = _selection.BoxId;
        CloudReply<bool> judged = await _admin.RunAsync((api, server, token, call) => api.JudgeAsync(server, token, boxId, row.Id, valid, note, call), cancellationToken);
        if (!judged.Succeeded)
        {
            return AdminText.Of(judged);
        }

        Flagged.Remove(row);
        HasFlagged = Flagged.Count > 0;
        return null;
    }

    internal async Task<string?> DecideAsync(PendingResultViewModel row, bool approve, string? note, CancellationToken cancellationToken)
    {
        Guid boxId = _selection.BoxId;
        CloudReply<bool> decided = await _admin.RunAsync((api, server, token, call) => api.ReviewAsync(server, token, boxId, row.Id, approve, note, call), cancellationToken);
        if (!decided.Succeeded && decided.Code != "not_pending")
        {
            return AdminText.Of(decided);
        }

        Results.Remove(row);
        Status = Results.Count == 0 ? AppResources.AdminNothingPending : string.Empty;
        return null;
    }

    /// <summary>The photo, fetched only when asked for and kept in the cache folder (the system may clear it).</summary>
    internal async Task<string?> PhotoAsync(Guid resultId, CancellationToken cancellationToken)
    {
        CloudReply<byte[]?> photo = await _admin.RunAsync((api, server, token, call) => api.PhotoAsync(server, token, resultId, call), cancellationToken);
        if (photo.Value is not { Length: > 0 } bytes)
        {
            return null;
        }

        string path = Path.Combine(_fileSystem.CacheDirectory, $"review-{resultId:N}.jpg");
        await File.WriteAllBytesAsync(path, bytes, cancellationToken);
        return path;
    }
}

public sealed partial class PendingResultViewModel : ObservableObject
{
    private readonly ReviewViewModel _review;

    public PendingResultViewModel(CloudPendingResult result, bool isMine, ReviewViewModel review)
    {
        ArgumentNullException.ThrowIfNull(result);
        _review = review;
        Id = result.Id;
        Athlete = isMine ? AppResources.AdminYou : result.DisplayName;
        Name = result.Name;
        WhenText = result.StartedAt.ToLocalTime().ToString("ddd d MMM · HH:mm", CultureInfo.CurrentCulture);
        ResultText = $"{WorkoutFormat.Time(result.TotalTime)} · {result.TotalMeters.ToString("N0", CultureInfo.CurrentCulture)} m";
        HasPhoto = result.HasPhoto;
        IsMine = isMine;
        NoteText = Status = string.Empty;
    }

    public Guid Id { get; }

    public string Athlete { get; }

    public string Name { get; }

    public string WhenText { get; }

    public string ResultText { get; }

    public bool HasPhoto { get; }

    /// <summary>The coach's own result: shown, but another coach decides it.</summary>
    public bool IsMine { get; }

    public bool CanDecide => !IsMine;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPhotoShown))]
    public partial string? PhotoPath { get; private set; }

    public bool IsPhotoShown => PhotoPath is not null;

    [ObservableProperty]
    public partial string NoteText { get; set; }

    [ObservableProperty]
    public partial string Status { get; private set; }

    [RelayCommand]
    private async Task ShowPhotoAsync(CancellationToken cancellationToken)
    {
        PhotoPath = await _review.PhotoAsync(Id, cancellationToken);
        Status = PhotoPath is null ? AppResources.AdminPhotoMissing : string.Empty;
    }

    [RelayCommand]
    private async Task ApproveAsync(CancellationToken cancellationToken)
        => Status = await _review.DecideAsync(this, approve: true, Note(), cancellationToken) ?? string.Empty;

    [RelayCommand]
    private async Task RejectAsync(CancellationToken cancellationToken)
    {
        if (Note() is null)
        {
            Status = AppResources.AdminRejectNeedsNote;
            return;
        }

        Status = await _review.DecideAsync(this, approve: false, Note(), cancellationToken) ?? string.Empty;
    }

    private string? Note() => string.IsNullOrWhiteSpace(NoteText) ? null : NoteText.Trim();
}

/// <summary>A result that looked wrong, and why, in words.</summary>
public sealed partial class FlaggedResultViewModel : ObservableObject
{
    private readonly ReviewViewModel _review;

    public FlaggedResultViewModel(CloudFlaggedResult result, bool isMine, ReviewViewModel review)
    {
        ArgumentNullException.ThrowIfNull(result);
        _review = review;
        Id = result.Id;
        Athlete = isMine ? AppResources.AdminYou : result.DisplayName;
        Name = result.Name;
        WhenText = result.StartedAt.ToLocalTime().ToString("ddd d MMM · HH:mm", CultureInfo.CurrentCulture);
        ResultText = $"{WorkoutFormat.Time(result.TotalTime)} · {result.TotalMeters.ToString("N0", CultureInfo.CurrentCulture)} m";
        Reasons = string.Join("\n", result.Suspicions.Select(ReasonOf));
        IsMine = isMine;
        NoteText = Status = string.Empty;
    }

    public Guid Id { get; }

    public string Athlete { get; }

    public string Name { get; }

    public string WhenText { get; }

    public string ResultText { get; }

    /// <summary>Why it looks wrong, one line each.</summary>
    public string Reasons { get; }

    /// <summary>The coach's own result: shown, but another coach decides it.</summary>
    public bool IsMine { get; }

    public bool CanDecide => !IsMine;

    [ObservableProperty]
    public partial string NoteText { get; set; }

    [ObservableProperty]
    public partial string Status { get; private set; }

    public static string ReasonOf(string code) => code switch
    {
        "watts_pace" => AppResources.SuspicionWattsPace,
        "record_pace" => AppResources.SuspicionRecordPace,
        "strokes" => AppResources.SuspicionStrokes,
        "stroke_length" => AppResources.SuspicionStrokeLength,
        "max_watts" => AppResources.SuspicionMaximumWatts,
        "heart_rate" => AppResources.SuspicionHeartRate,
        "unsigned" => AppResources.SuspicionUnsigned,
        "bad_signature" => AppResources.SuspicionBadSignature,
        "trace" => AppResources.SuspicionTrace,
        _ => code,
    };

    [RelayCommand]
    private async Task ValidAsync(CancellationToken cancellationToken)
        => Status = await _review.JudgeAsync(this, valid: true, Note(), cancellationToken) ?? string.Empty;

    [RelayCommand]
    private async Task DisqualifyAsync(CancellationToken cancellationToken)
    {
        if (Note() is null)
        {
            Status = AppResources.AdminRejectNeedsNote;
            return;
        }

        Status = await _review.JudgeAsync(this, valid: false, Note(), cancellationToken) ?? string.Empty;
    }

    private string? Note() => string.IsNullOrWhiteSpace(NoteText) ? null : NoteText.Trim();
}

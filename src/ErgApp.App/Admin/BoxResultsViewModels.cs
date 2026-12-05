using System.Collections.ObjectModel;
using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.App.Navigation;
using ErgApp.App.Resources.Strings;
using ErgApp.App.Workout;
using ErgApp.Application.Cloud;

using BoxAdminService = ErgApp.Application.Cloud.BoxAdmin;

namespace ErgApp.App.Admin;

/// <summary>
/// The box's results for its coaches, newest first: a wrong one is archived (never edited; its athlete types in the
/// right one by hand) and one recorded on the wrong phone goes to the member who did it. A coach's own results are
/// listed but another coach acts on them.
/// </summary>
public sealed partial class BoxResultsViewModel : ObservableObject
{
    private readonly BoxAdminService _admin;
    private readonly AdminSelection _selection;
    private readonly IDialogs _dialogs;
    private readonly IShare _share;
    private readonly IFileSystem _fileSystem;
    private DateTimeOffset? _next;
    private IReadOnlyList<CloudMember> _members = [];

    public BoxResultsViewModel(BoxAdminService admin, AdminSelection selection, IDialogs dialogs, IShare share, IFileSystem fileSystem)
    {
        _admin = admin;
        _selection = selection;
        _dialogs = dialogs;
        _share = share;
        _fileSystem = fileSystem;
        Status = string.Empty;
    }

    public ObservableCollection<BoxResultRowViewModel> Results { get; } = [];

    [ObservableProperty]
    public partial bool HasMore { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoResults), nameof(ShowsStatus))]
    public partial string Status { get; private set; }

    /// <summary>Nothing in the box yet: an empty state that says where results come from.</summary>
    public bool HasNoResults => Status == AppResources.AdminNoResults;

    public bool ShowsStatus => Status.Length > 0 && !HasNoResults;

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
        CloudReply<IReadOnlyList<CloudMember>> members = await _admin.RunAsync((api, server, token, call) => api.MembersAsync(server, token, box.BoxId, call), cancellationToken);
        _members = members.Value ?? [];
        Results.Clear();
        _next = null;
        await LoadPageAsync(cancellationToken);
    }

    [RelayCommand]
    private Task MoreAsync(CancellationToken cancellationToken) => LoadPageAsync(cancellationToken);

    private async Task LoadPageAsync(CancellationToken cancellationToken)
    {
        Guid boxId = _selection.BoxId;
        Guid? me = await _admin.MeAsync(cancellationToken);
        DateTimeOffset? before = _next;
        CloudReply<CloudBoxResultsPage> page = await _admin.RunAsync((api, server, token, call) => api.BoxResultsAsync(server, token, boxId, before, call), cancellationToken);
        foreach (CloudBoxResult result in page.Value?.Items ?? [])
        {
            Results.Add(new BoxResultRowViewModel(result, result.UserId == me, this));
        }

        _next = page.Value?.Next;
        HasMore = _next is not null;
        Status = page.Succeeded ? (Results.Count == 0 ? AppResources.AdminNoResults : string.Empty) : AdminText.Of(page);
    }

    /// <summary>The longest export: 40 pages of 50, the box's last 2,000 results.</summary>
    private const int MostPagesToExport = 40;

    /// <summary>The box's results as a spreadsheet, newest 2,000 at most, through the share sheet.</summary>
    [RelayCommand]
    private async Task ExportCsvAsync(CancellationToken cancellationToken)
    {
        Guid boxId = _selection.BoxId;
        List<CloudBoxResult> all = [];
        DateTimeOffset? before = null;
        for (int page = 0; page < MostPagesToExport; page++)
        {
            DateTimeOffset? from = before;
            CloudReply<CloudBoxResultsPage> reply = await _admin.RunAsync((api, server, token, call) => api.BoxResultsAsync(server, token, boxId, from, call), cancellationToken);
            if (!reply.Succeeded)
            {
                Status = AdminText.Of(reply);
                return;
            }

            all.AddRange(reply.Value!.Items);
            before = reply.Value.Next;
            if (before is null)
            {
                break;
            }
        }

        if (all.Count == 0)
        {
            Status = AppResources.AdminNoResults;
            return;
        }

        string path = Path.Combine(_fileSystem.CacheDirectory, $"splitbox-box-{DateTime.Now:yyyyMMdd-HHmm}.csv");
        await File.WriteAllBytesAsync(path, BoxResultsCsv.Of(all), cancellationToken);
        await _share.RequestAsync(new ShareFileRequest { Title = AppResources.AdminBoxResults, File = new ShareFile(path, "text/csv") });
    }

    internal async Task<string?> ArchiveAsync(BoxResultRowViewModel row, bool archived, CancellationToken cancellationToken)
    {
        if (archived && !await _dialogs.ConfirmAsync(AppResources.AdminArchiveTitle, Localized.Format(AppResources.AdminArchiveQuestion, row.Name, row.Athlete), AppResources.AdminArchive, AppResources.Cancel))
        {
            return null;
        }

        Guid boxId = _selection.BoxId;
        CloudReply<bool> done = await _admin.RunAsync((api, server, token, call) => api.ArchiveResultAsync(server, token, boxId, row.Id, archived, call), cancellationToken);
        if (!done.Succeeded)
        {
            return AdminText.Of(done);
        }

        row.MarkArchived(archived);
        return null;
    }

    internal async Task<string?> TransferAsync(BoxResultRowViewModel row, CancellationToken cancellationToken)
    {
        List<CloudMember> others = [.. _members.Where(member => !member.IsSuspended && member.UserId != row.UserId).OrderBy(member => member.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
        if (others.Count == 0)
        {
            return AppResources.AdminTransferNobody;
        }

        List<string> names = [.. others.Select(member => member.Email is { Length: > 0 } email ? $"{member.DisplayName} · {email}" : member.DisplayName)];
        string? chosen = await _dialogs.ChooseAsync(AppResources.AdminTransferTitle, AppResources.Cancel, names);
        if (chosen is null)
        {
            return null;
        }

        CloudMember athlete = others[names.IndexOf(chosen)];
        if (!await _dialogs.ConfirmAsync(AppResources.AdminTransferTitle, Localized.Format(AppResources.AdminTransferQuestion, row.Name, row.Athlete, athlete.DisplayName), AppResources.AdminTransfer, AppResources.Cancel))
        {
            return null;
        }

        Guid boxId = _selection.BoxId;
        CloudReply<bool> done = await _admin.RunAsync((api, server, token, call) => api.TransferResultAsync(server, token, boxId, row.Id, athlete.UserId, call), cancellationToken);
        if (!done.Succeeded)
        {
            return AdminText.Of(done);
        }

        row.GivenTo(athlete);
        return null;
    }
}

/// <summary>A result of the box in the coaches' list, with what can be done with it.</summary>
public sealed partial class BoxResultRowViewModel : ObservableObject
{
    private readonly BoxResultsViewModel _list;
    private readonly CloudBoxResult _result;

    public BoxResultRowViewModel(CloudBoxResult result, bool isMine, BoxResultsViewModel list)
    {
        ArgumentNullException.ThrowIfNull(result);
        _result = result;
        _list = list;
        Id = result.Id;
        UserId = result.UserId;
        IsMine = isMine;
        Athlete = isMine ? AppResources.AdminYou : result.DisplayName;
        Name = result.Name;
        WhenText = result.StartedAt.ToLocalTime().ToString("ddd d MMM · HH:mm", CultureInfo.CurrentCulture);
        ResultText = $"{WorkoutFormat.Time(result.TotalTime)} · {result.TotalMeters.ToString("N0", CultureInfo.CurrentCulture)} m · {result.TotalCalories} cal";
        IsArchived = result.IsArchived;
        Status = string.Empty;
        Flags = FlagsOf();
    }

    public Guid Id { get; }

    public Guid UserId { get; private set; }

    public string Name { get; }

    public string WhenText { get; }

    public string ResultText { get; }

    /// <summary>The coach's own result: listed, but another coach acts on it.</summary>
    public bool IsMine { get; }

    [ObservableProperty]
    public partial string Athlete { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanArchive), nameof(CanRestore), nameof(CanTransfer))]
    public partial bool IsArchived { get; private set; }

    /// <summary>What is special about it, in a line: archived, above the cadence cap, hidden, typed in by hand…</summary>
    [ObservableProperty]
    public partial string Flags { get; private set; }

    [ObservableProperty]
    public partial string Status { get; private set; }

    public bool CanArchive => !IsMine && !IsArchived;

    public bool CanRestore => !IsMine && IsArchived;

    public bool CanTransfer => !IsMine && !IsArchived;

    [RelayCommand]
    private async Task ArchiveAsync(CancellationToken cancellationToken) => Status = await _list.ArchiveAsync(this, archived: true, cancellationToken) ?? string.Empty;

    [RelayCommand]
    private async Task RestoreAsync(CancellationToken cancellationToken) => Status = await _list.ArchiveAsync(this, archived: false, cancellationToken) ?? string.Empty;

    [RelayCommand]
    private async Task TransferAsync(CancellationToken cancellationToken) => Status = await _list.TransferAsync(this, cancellationToken) ?? string.Empty;

    internal void MarkArchived(bool archived)
    {
        IsArchived = archived;
        Flags = FlagsOf();
    }

    internal void GivenTo(CloudMember athlete)
    {
        UserId = athlete.UserId;
        Athlete = athlete.DisplayName;
        Status = Localized.Format(AppResources.AdminTransferred, athlete.DisplayName);
    }

    private string FlagsOf() => string.Join(" · ", new[]
    {
        IsArchived ? AppResources.AdminFlagArchived : null,
        _result.BrokeRateCap ? AppResources.AdminFlagRateCap : null,
        _result.IsDisqualified ? AppResources.AdminFlagDisqualified : null,
        _result.IsHidden ? AppResources.AdminFlagHidden : null,
        _result.IsManual ? AppResources.AdminFlagManual : null,
    }.OfType<string>());
}

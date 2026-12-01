using System.Globalization;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using ErgApp.Application.Cloud;

namespace ErgApp.App.Wods;

/// <summary>
/// «Me gusta» on a ranking row: a heart with how many like it. One's own result shows the count but cannot be liked.
/// It changes on screen at once and goes back if the server does not take it (no network, no longer visible).
/// </summary>
public sealed partial class LikeViewModel : ObservableObject
{
    private readonly Guid _resultId;
    private readonly ResultLiking? _liking;

    public LikeViewModel(CloudRankingRow row, bool isMine, ResultLiking? liking)
    {
        ArgumentNullException.ThrowIfNull(row);
        _resultId = row.ResultId;
        _liking = liking;
        Count = row.Likes;
        IsLiked = row.LikedByMe;
        CanLike = !isMine && liking is not null && row.ResultId != Guid.Empty;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text), nameof(IsShown))]
    public partial int Count { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Text))]
    public partial bool IsLiked { get; private set; }

    public bool CanLike { get; }

    /// <summary>Shown when it can be liked, or when one's own result has likes.</summary>
    public bool IsShown => CanLike || Count > 0;

    public string Text => $"{(IsLiked ? "♥" : "♡")} {Count.ToString(CultureInfo.CurrentCulture)}";

    [RelayCommand]
    private async Task ToggleAsync(CancellationToken cancellationToken)
    {
        if (!CanLike)
        {
            return;
        }

        bool like = !IsLiked;
        IsLiked = like;
        Count += like ? 1 : -1;
        CloudReply<bool> done = await _liking!.SetAsync(_resultId, like, cancellationToken);
        if (!done.Succeeded)
        {
            IsLiked = !like;
            Count += like ? -1 : 1;
        }
    }
}

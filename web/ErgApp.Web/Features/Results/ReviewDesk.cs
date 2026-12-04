using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Results;
using ErgApp.Web.Resources;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Results;

/// <summary>
/// The results that wait for a coach, as in the app: those typed in by hand (with their photo), approved or rejected
/// with a note; and those read from the monitor that looked wrong, kept or taken out of the rankings. A coach's own
/// result is shown but never decided here: another coach of the box decides it.
/// </summary>
public sealed class ReviewDesk(Api api, Session session) : Desk
{
    public const int PageSize = 50;

    private readonly Dictionary<Guid, string> _notes = [];
    private readonly Dictionary<Guid, string> _photos = [];

    public IReadOnlyList<ResultSummaryResponse> Pending { get; private set; } = [];

    public IReadOnlyList<ResultSummaryResponse> Flagged { get; private set; } = [];

    public bool CanReview => session.Box is not null && session.CanCoach;

    public bool IsMine(ResultSummaryResponse result) => result?.UserId == session.Account?.Id;

    public string NoteOf(Guid resultId) => _notes.GetValueOrDefault(resultId, string.Empty);

    public void Write(Guid resultId, string? note) => _notes[resultId] = note ?? string.Empty;

    /// <summary>The photo of the monitor, once fetched, as an image the page can show from memory.</summary>
    public string? PhotoOf(Guid resultId) => _photos.GetValueOrDefault(resultId);

    public Task LoadAsync() => !CanReview ? Task.CompletedTask : RunAsync(async () =>
    {
        string results = $"v1/boxes/{session.Box!.BoxId}/results";
        Pending = [.. ((await api.GetAsync($"{results}?pending=true&take={PageSize}", ContractsJsonContext.Default.ResultsPageResponse))?.Items ?? []).OrderBy(result => result.StartedAt)];
        Flagged = [.. ((await api.GetAsync($"{results}?flagged=true&take={PageSize}", ContractsJsonContext.Default.ResultsPageResponse))?.Items ?? []).OrderBy(result => result.StartedAt)];
    });

    public Task ShowPhotoAsync(ResultSummaryResponse result) => RunAsync(async () =>
    {
        ArgumentNullException.ThrowIfNull(result);
        byte[] photo = await api.GetBytesAsync($"v1/results/{result.Id}/photo");
        if (photo.Length == 0)
        {
            Refuse(WebTexts.AdminPhotoMissing);
            return;
        }

        _photos[result.Id] = $"data:image/jpeg;base64,{Convert.ToBase64String(photo)}";
    });

    /// <summary>Approves a result typed in by hand, or rejects it with a note (the athlete is told why).</summary>
    public async Task DecideAsync(ResultSummaryResponse result, bool approve)
    {
        ArgumentNullException.ThrowIfNull(result);
        string? note = Note(result.Id);
        if (!approve && note is null)
        {
            Refuse(WebTexts.AdminRejectNeedsNote);
            return;
        }

        bool decided = await RunAsync(() => api.SendAsync(HttpMethod.Post, $"v1/boxes/{session.Box!.BoxId}/results/{result.Id}/review", new ReviewResultRequest(approve, note), ContractsJsonContext.Default.ReviewResultRequest));
        if (decided || Problem == WebTexts.AdminNotPending)
        {
            Pending = [.. Pending.Where(other => other.Id != result.Id)];
        }
    }

    /// <summary>Says a flagged result is fine, or takes it out of the rankings with a note.</summary>
    public async Task JudgeAsync(ResultSummaryResponse result, bool valid)
    {
        ArgumentNullException.ThrowIfNull(result);
        string? note = Note(result.Id);
        if (!valid && note is null)
        {
            Refuse(WebTexts.AdminRejectNeedsNote);
            return;
        }

        if (await RunAsync(() => api.SendAsync(HttpMethod.Post, $"v1/boxes/{session.Box!.BoxId}/results/{result.Id}/verdict", new ResultVerdictRequest(valid, note), ContractsJsonContext.Default.ResultVerdictRequest)))
        {
            Flagged = [.. Flagged.Where(other => other.Id != result.Id)];
        }
    }

    /// <summary>Why a result looked wrong, in words.</summary>
    public static string ReasonOf(string code) => code switch
    {
        ResultSuspicions.WattsPace => WebTexts.SuspicionWattsPace,
        ResultSuspicions.RecordPace => WebTexts.SuspicionRecordPace,
        ResultSuspicions.Strokes => WebTexts.SuspicionStrokes,
        ResultSuspicions.StrokeLength => WebTexts.SuspicionStrokeLength,
        ResultSuspicions.MaximumWatts => WebTexts.SuspicionMaximumWatts,
        ResultSuspicions.HeartRate => WebTexts.SuspicionHeartRate,
        ResultSuspicions.NotSigned => WebTexts.SuspicionUnsigned,
        ResultSuspicions.BadSignature => WebTexts.SuspicionBadSignature,
        ResultSuspicions.Trace => WebTexts.SuspicionTrace,
        _ => code,
    };

    private string? Note(Guid resultId) => string.IsNullOrWhiteSpace(NoteOf(resultId)) ? null : NoteOf(resultId).Trim();
}

using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Wods;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Wods;

namespace ErgApp.Server.Application.Live;

/// <summary>
/// What a live session looks like at this moment for the box's screen, the coach and the athletes: the live numbers
/// and the WOD's provisional ranking, read at most every few seconds however many screens ask. While the WOD hides its
/// ranking until it closes, the screen hides it too.
/// </summary>
public sealed class LiveBoard(LiveSessions sessions, IAccountStore accounts, IWodStore wods, WodRanking ranking)
{
    public const int MaximumRankingRows = 200;

    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(5);

    public async Task<LiveSnapshot?> SnapshotAsync(Guid sessionId, bool withScreens, CancellationToken cancellationToken)
    {
        if (!sessions.TryWith(sessionId, session => (View: session.View(sessions.Now), session.Board), out (LiveSessionView View, BoardCache? Board) state))
        {
            return null;
        }

        BoardCache board = state.Board is { } cached && sessions.Now - cached.ReadAt < Fresh
            ? cached
            : await ReadAsync(state.View.BoxId, state.View.Wod.Id, cancellationToken);
        if (!ReferenceEquals(board, state.Board))
        {
            sessions.TryWith(sessionId, session => session.Board = board, out _);
        }

        return new LiveSnapshot(state.View, board.Rows, board.Hidden, withScreens ? sessions.Screens.OfSession(sessionId) : []);
    }

    private async Task<BoardCache> ReadAsync(Guid boxId, Guid wodId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = sessions.Now;
        Box? box = await accounts.FindBoxAsync(boxId, cancellationToken);
        Wod? wod = await wods.FindAsync(wodId, cancellationToken);
        if (box is null || wod is null || wod.BoxId != boxId)
        {
            return new BoardCache(now, [], false);
        }

        if (wod.RankingHiddenAt(now))
        {
            return new BoardCache(now, [], true);
        }

        IReadOnlyList<WodRankingRow> rows = await ranking.BoardAsync(box, wod, cancellationToken);
        return new BoardCache(now, [.. rows.Take(MaximumRankingRows).Select(row => new LiveBoardRow(
            row.Position,
            row.Athlete.UserId,
            row.Athlete.ScreenName,
            row.Result.IsScaled,
            row.Athlete.Sex,
            row.Athlete.AgeBand,
            row.Result.IsFinished,
            row.Result.TotalTime,
            row.Result.CompletedSegments,
            row.Result.PartialWork,
            row.Result.TotalMeters,
            row.Result.TotalCalories))], false);
    }
}

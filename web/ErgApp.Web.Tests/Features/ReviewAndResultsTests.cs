using System.Net;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Results;
using ErgApp.Web.Features.Results;
using ErgApp.Web.Tests.Support;

namespace ErgApp.Web.Tests.Features;

public sealed class ReviewAndResultsTests
{
    private static ResultSummaryResponse Result(Guid userId, string name = "Ana", string origin = ResultOrigins.Manual, string review = ResultReviews.Pending, bool archived = false, params string[] suspicions)
        => new(Guid.NewGuid(), userId, name, Panel.BoxId, "2000 m", origin, ResultScorings.ForTime, Make.Now.AddHours(-2), true, 452_300, 2000, 120, 1, 1, 0, review, true, null,
            Suspicions: suspicions, Archived: archived);

    [Fact]
    public async Task AResultTypedInByHand_IsApprovedOrRejectedWithANote_AndACoachsOwnIsNotTheirsToDecide()
    {
        using Panel panel = new();
        ResultSummaryResponse ana = Result(Guid.NewGuid());
        ResultSummaryResponse mine = Result(panel.Account.Id, "Marta");
        panel.Server
            .On(HttpMethod.Get, Panel.Box("results?pending=true&take=50"), new ResultsPageResponse([ana, mine], null), ContractsJsonContext.Default.ResultsPageResponse)
            .On(HttpMethod.Get, Panel.Box("results?flagged=true&take=50"), new ResultsPageResponse([], null), ContractsJsonContext.Default.ResultsPageResponse)
            .Empty(HttpMethod.Post, Panel.Box($"results/{ana.Id}/review"));
        ReviewDesk desk = new(panel.Api, panel.Session);
        await desk.LoadAsync();

        await desk.DecideAsync(ana, approve: false);
        string? withoutNote = desk.Problem;
        desk.Write(ana.Id, "  La foto no se lee  ");
        await desk.DecideAsync(ana, approve: false);

        Assert.True(desk.IsMine(mine));
        Assert.Equal("Escribe una nota para que el atleta sepa por qué.", withoutNote);
        Assert.Contains("\"approve\":false", panel.Server.Requests[^1].Body, StringComparison.Ordinal);
        Assert.Contains("\"note\":\"La foto no se lee\"", panel.Server.Requests[^1].Body, StringComparison.Ordinal);
        Assert.Equal([mine.Id], desk.Pending.Select(result => result.Id));
    }

    [Fact]
    public async Task AnotherCoachGotThereFirst_TheResultLeavesTheList_SayingSo()
    {
        using Panel panel = new();
        ResultSummaryResponse ana = Result(Guid.NewGuid());
        panel.Server
            .On(HttpMethod.Get, Panel.Box("results?pending=true&take=50"), new ResultsPageResponse([ana], null), ContractsJsonContext.Default.ResultsPageResponse)
            .On(HttpMethod.Get, Panel.Box("results?flagged=true&take=50"), new ResultsPageResponse([], null), ContractsJsonContext.Default.ResultsPageResponse)
            .Problem(HttpMethod.Post, Panel.Box($"results/{ana.Id}/review"), HttpStatusCode.Conflict, ErrorCodes.NotPending);
        ReviewDesk desk = new(panel.Api, panel.Session);
        await desk.LoadAsync();

        await desk.DecideAsync(ana, approve: true);

        Assert.Empty(desk.Pending);
        Assert.Equal("Otro coach ya lo ha revisado.", desk.Problem);
    }

    [Fact]
    public async Task AFlaggedResult_SaysWhyInWords_AndTheMonitorsPhotoComesFromMemory()
    {
        using Panel panel = new();
        ResultSummaryResponse odd = Result(Guid.NewGuid(), origin: ResultOrigins.Monitor, review: ResultReviews.NotNeeded, suspicions: [ResultSuspicions.RecordPace, ResultSuspicions.Trace]);
        panel.Server
            .On(HttpMethod.Get, Panel.Box("results?pending=true&take=50"), new ResultsPageResponse([], null), ContractsJsonContext.Default.ResultsPageResponse)
            .On(HttpMethod.Get, Panel.Box("results?flagged=true&take=50"), new ResultsPageResponse([odd], null), ContractsJsonContext.Default.ResultsPageResponse)
            .On(HttpMethod.Get, $"v1/results/{odd.Id}/photo", _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) })
            .Empty(HttpMethod.Post, Panel.Box($"results/{odd.Id}/verdict"));
        ReviewDesk desk = new(panel.Api, panel.Session);
        await desk.LoadAsync();

        await desk.ShowPhotoAsync(odd);
        await desk.JudgeAsync(odd, valid: true);

        Assert.Equal(["Más rápido que el récord mundial", "Lo que dijo el monitor segundo a segundo no cuadra con los totales"], odd.Suspicions!.Select(ReviewDesk.ReasonOf));
        Assert.Equal("data:image/jpeg;base64,AQID", desk.PhotoOf(odd.Id));
        Assert.Empty(desk.Flagged);
    }

    [Fact]
    public async Task TheBoxsResults_ComePageByPage_AreArchivedAndGivenToWhoDidThem()
    {
        using Panel panel = new();
        Guid bru = Guid.NewGuid();
        ResultSummaryResponse first = Result(Guid.NewGuid(), review: ResultReviews.NotNeeded);
        ResultSummaryResponse older = Result(Guid.NewGuid(), review: ResultReviews.NotNeeded);
        DateTimeOffset next = Make.Now.AddDays(-3);
        panel.Server
            .On(HttpMethod.Get, Panel.Box("results?take=50"), new ResultsPageResponse([first], next), ContractsJsonContext.Default.ResultsPageResponse)
            .On(HttpMethod.Get, Panel.Box($"results?take=50&before={Uri.EscapeDataString(next.ToString("O", System.Globalization.CultureInfo.InvariantCulture))}"), new ResultsPageResponse([older], null), ContractsJsonContext.Default.ResultsPageResponse)
            .On(HttpMethod.Get, Panel.Box("members"), [Make.Member(bru, "Bru"), Make.Member(Guid.NewGuid(), "Suspendida", suspended: true)], ContractsJsonContext.Default.IReadOnlyListMemberResponse)
            .Empty(HttpMethod.Put, Panel.Box($"results/{first.Id}/archived"))
            .Empty(HttpMethod.Put, Panel.Box($"results/{older.Id}/athlete"));
        BoxResultsBook book = new(panel.Api, panel.Session);

        await book.LoadAsync();
        await book.MoreAsync();
        await book.ArchiveAsync(first, archived: true);
        book.MoveTo = bru.ToString();
        await book.TransferAsync(older);

        Assert.Equal(2, book.Items.Count);
        Assert.Null(book.Next);
        Assert.Equal(["Bru"], book.Members.Select(member => member.DisplayName));
        Assert.True(book.Items[0].Archived);
        Assert.Equal((bru, "Bru"), (book.Items[1].UserId, book.Items[1].DisplayName));
        Assert.Equal("Ahora es de Bru.", book.Notice);
    }

    [Fact]
    public void TheSpreadsheet_IsTheAppsOne_AndNoCellCanBeAFormula()
    {
        using Panel panel = new();
        ResultSummaryResponse sneaky = Result(Guid.NewGuid(), "=HYPERLINK(\"x\")", archived: true) with { Name = "Remo; 2k" };

        Assert.Equal("'=HYPERLINK(\"x\")", BoxResultsBook.Cell("=HYPERLINK(\"x\")").Trim('"').Replace("\"\"", "\"", StringComparison.Ordinal));
        Assert.Equal("\"Remo; 2k\"", BoxResultsBook.Cell("Remo; 2k"));
        Assert.Equal(["Archivado", "Apuntado a mano"], BoxResultsBook.FlagsOf(sneaky));
    }
}

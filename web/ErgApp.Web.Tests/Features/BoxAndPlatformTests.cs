using System.Net;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Contests;
using ErgApp.Contracts.V1.GlobalEvents;
using ErgApp.Contracts.V1.Platform;
using ErgApp.Contracts.V1.Results;
using ErgApp.Web.Features.Box;
using ErgApp.Web.Features.Platform;
using ErgApp.Web.Services;
using ErgApp.Web.Tests.Support;

namespace ErgApp.Web.Tests.Features;

public sealed class BoxAndPlatformTests
{
    private static MemberResponse Member(string name, bool coach = false, bool manager = false, bool suspended = false, bool pending = false, string? email = null)
        => new(Guid.NewGuid(), name, email ?? $"{name.ToLowerInvariant()}@box.com", manager, coach, suspended, Make.Now.AddDays(-10), pending);

    [Fact]
    public async Task Members_AreSearchedAndFiltered_AndRequestsWaitApart()
    {
        using Panel panel = new(manager: true);
        panel.Server
            .On(HttpMethod.Get, Panel.Box("members"), [Member("Ana", coach: true), Member("Bru", manager: true), Member("Carla", suspended: true), Member("Dani", pending: true)], ContractsJsonContext.Default.IReadOnlyListMemberResponse)
            .On(HttpMethod.Get, Panel.Box("join-code"), new JoinCodeResponse("ABCD2345"), ContractsJsonContext.Default.JoinCodeResponse);
        MembersDesk desk = new(panel.Api, panel.Session);

        await desk.LoadAsync();
        string[] all = [.. desk.Shown.Select(member => member.DisplayName)];
        desk.Filter = MembersDesk.Coaches;
        string[] coaches = [.. desk.Shown.Select(member => member.DisplayName)];
        desk.Filter = MembersDesk.All;
        desk.Search = "BRU@";
        string[] found = [.. desk.Shown.Select(member => member.DisplayName)];

        Assert.Equal(["Ana", "Bru", "Carla"], all);
        Assert.Equal(["Ana"], coaches);
        Assert.Equal(["Bru"], found);
        Assert.Equal("Dani", Assert.Single(desk.Requests).DisplayName);
        Assert.Equal(("ABCD-2345", 3), (desk.JoinCodeText, desk.Count));
    }

    [Fact]
    public async Task SomeoneAddedByHand_GetsATemporaryPasswordShownOnce_OrKeepsTheirs()
    {
        using Panel panel = new(manager: true);
        panel.Server
            .On(HttpMethod.Get, Panel.Box("members"), [], ContractsJsonContext.Default.IReadOnlyListMemberResponse)
            .On(HttpMethod.Post, Panel.Box("members"), new CreatedMemberResponse(Guid.NewGuid(), "nuevo@box.com", "tmp-Abc-123"), ContractsJsonContext.Default.CreatedMemberResponse);
        MembersDesk desk = new(panel.Api, panel.Session) { NewEmail = " nuevo@box.com ", NewIsCoach = true };

        await desk.AddAsync();
        (string who, string password) = desk.Password!.Value;
        desk.ForgetPassword();

        Assert.Equal(("nuevo@box.com", "tmp-Abc-123"), (who, password));
        Assert.Null(desk.Password);
        Assert.Contains("\"isCoach\":true", panel.Server.Requests.Single(request => request.Method == HttpMethod.Post).Body, StringComparison.Ordinal);
        Assert.Equal((string.Empty, false), (desk.NewEmail, desk.NewIsCoach));
    }

    [Fact]
    public async Task LeavingTheBoxWithoutAManager_IsRefusedInWords()
    {
        using Panel panel = new(manager: true);
        MemberResponse bru = Member("Bru", manager: true);
        panel.Server.Problem(HttpMethod.Put, Panel.Box($"members/{bru.UserId}/permissions"), HttpStatusCode.Conflict, ErrorCodes.LastManager);
        MembersDesk desk = new(panel.Api, panel.Session);

        await desk.ChangeRolesAsync(bru, canManage: false, isCoach: false);

        Assert.Equal("El box necesita al menos un gestor: asigna el rol a otra persona antes.", desk.Problem);
    }

    [Theory]
    [InlineData("", true, new int[0])]
    [InlineData("19, 30;40 50", true, new[] { 19, 30, 40, 50 })]
    [InlineData("30, 19", false, new int[0])]
    [InlineData("9", false, new int[0])]
    [InlineData("veinte", false, new int[0])]
    public void AgeGroups_AreTheAgesWhereEachStarts(string text, bool valid, int[] expected)
    {
        Assert.Equal(valid, BoxSettings.TryReadAgeLimits(text, out IReadOnlyList<int> limits));
        if (valid)
        {
            Assert.Equal(expected, limits);
        }
    }

    [Fact]
    public async Task SavingTheBox_SendsOnlyWhatChanged()
    {
        using Panel panel = new(manager: true);
        panel.Server
            .On(HttpMethod.Get, Panel.Box(string.Empty).TrimEnd('/'), new BoxResponse(Panel.BoxId, "Box Splitbox", true, true, 12, Make.Now.AddYears(-1), "Europe/Madrid"), ContractsJsonContext.Default.BoxResponse)
            .Empty(HttpMethod.Put, Panel.Box(string.Empty).TrimEnd('/'))
            .On(HttpMethod.Get, "v1/me", panel.Account, ContractsJsonContext.Default.AccountResponse);
        BoxSettings settings = new(panel.Api, panel.Session);
        await settings.LoadAsync();

        settings.Name = "Box Splitbox Centro";
        await settings.SaveAsync();

        Assert.Equal([HttpMethod.Put], panel.Server.Requests.Where(request => request.Method != HttpMethod.Get).Select(request => request.Method));
        Assert.Contains("Box Splitbox Centro", panel.Server.Requests.Single(request => request.Method == HttpMethod.Put).Body, StringComparison.Ordinal);
        Assert.Equal("Guardado.", settings.Notice);
    }

    [Fact]
    public async Task EveryPlatformAction_NeedsAReason_AndCarriesIt()
    {
        using Panel panel = new();
        PlatformAccountResponse ana = new(Guid.NewGuid(), "ana@box.com", "Ana", false, false, null, Make.Now.AddDays(-30));
        panel.Server
            .On(HttpMethod.Get, "v1/platform/accounts?email=ana%40box.com", ana, ContractsJsonContext.Default.PlatformAccountResponse)
            .Empty(HttpMethod.Post, $"v1/platform/accounts/{ana.Id}/block");
        PlatformDesk desk = new(panel.Api, panel.Session) { FindEmail = " ana@box.com " };

        await desk.FindAsync();
        await desk.BlockAsync(block: true);
        string? withoutReason = desk.Problem;
        desk.Reason = "Lo pide por correo";
        await desk.BlockAsync(block: true);

        Assert.Equal("Indica un motivo.", withoutReason);
        Assert.True(desk.Account!.IsBlocked);
        Assert.Contains("\"reason\":\"Lo pide por correo\"", panel.Server.Requests[^1].Body, StringComparison.Ordinal);
        Assert.Equal(string.Empty, desk.Reason);
    }

    [Fact]
    public async Task AnUnknownEmail_SaysThereIsNoSuchAccount()
    {
        using Panel panel = new();
        PlatformDesk desk = new(panel.Api, panel.Session) { FindEmail = "nadie@box.com" };

        await desk.FindAsync();

        Assert.Equal("No hay ninguna cuenta con ese correo.", desk.Problem);
    }

    [Fact]
    public async Task AGlobalWod_IsTheWorkoutWrittenInBlocks_OpenBetweenItsMoments()
    {
        using Panel panel = new();
        panel.Server.Empty(HttpMethod.Post, "v1/platform/global/wods");
        GlobalEventsDesk desk = new(panel.Api, panel.Session) { Reason = "Reto de Navidad" };
        WodDraft draft = new() { Title = "Navidad", AllDay = false, OpensAt = new DateTime(2026, 12, 24, 8, 0, 0), ClosesAt = new DateTime(2026, 12, 26, 22, 0, 0) };
        draft.AddMachine(ResultMachines.Row, 500);
        draft.Blocks[0].Rounds = 4;

        bool saved = await desk.SaveWodAsync(draft);

        Assert.True(saved);
        string body = panel.Server.Requests[^1].Body;
        Assert.Contains("\"reason\":\"Reto de Navidad\"", body, StringComparison.Ordinal);
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Count(body, "\"machine\":\"row\""));
    }

    [Fact]
    public async Task TheCopies_KeepTheirDays_AndTheirSavedPasswordWhenLeftEmpty()
    {
        using Panel panel = new();
        panel.Server.On(HttpMethod.Put, "v1/platform/backup", new BackupSettingsResponse(true, BackupDestinations.S3, "https://s3.test", "key", true, "copias", "eu", 30, Make.Now, null, null, null, null), ContractsJsonContext.Default.BackupSettingsResponse);
        BackupForm form = new(panel.Api, panel.Session) { Enabled = true, Destination = BackupDestinations.S3, Address = "https://s3.test", User = "key", KeepDays = "0" };

        await form.SaveAsync();
        string? badDays = form.Problem;
        form.KeepDays = "30";
        form.Reason = "Nuevo bucket";
        await form.SaveAsync();

        Assert.Equal("Los días a guardar tienen que ser un número entero, 1 o más.", badDays);
        Assert.Contains("\"secret\":null", panel.Server.Requests[^1].Body, StringComparison.Ordinal);
        Assert.Equal(" (guardada: vacía la mantiene)", form.SecretLabel[WebTextsSecretLabelLength..]);
    }

    private static int WebTextsSecretLabelLength => ErgApp.Web.Resources.WebTexts.BackupSecretS3.Length;
}

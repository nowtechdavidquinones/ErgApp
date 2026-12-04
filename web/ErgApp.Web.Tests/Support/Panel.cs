using System.Globalization;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Web.Services;

namespace ErgApp.Web.Tests.Support;

/// <summary>A signed-in panel against a fake server: a coach (and manager, if asked) of one box, in Spanish.</summary>
internal sealed class Panel : IDisposable
{
    public static readonly Guid BoxId = Guid.Parse("7b1f5f55-8a8e-4a50-9d0c-6c2a7f0f0b11");

    public Panel(bool manager = false, bool coach = true, string language = Language.Spanish)
    {
        Language.Apply(language);
        Account = new AccountResponse(Guid.NewGuid(), "coach@box.com", "Marta", false, false,
            [new BoxMembershipResponse(BoxId, "Box Splitbox", manager, coach, false, false)]);
        Server = new FakeServer();
        Session = new Session();
        Session.Start(new WebSessionResponse("token-1", DateTimeOffset.UtcNow.AddMinutes(15), false));
        Session.Know(Account);
        Api = new Api(new HttpClient(Server) { BaseAddress = FakeServer.Address }, Session);
    }

    public AccountResponse Account { get; }

    public FakeServer Server { get; }

    public Session Session { get; }

    public Api Api { get; }

    public static string Box(string rest) => $"v1/boxes/{BoxId}/{rest}";

    public void Dispose() => Api.Dispose();

    /// <summary>The culture tests write numbers and dates in, whatever the machine's.</summary>
    public static CultureInfo Spanish => CultureInfo.GetCultureInfo("es-ES");
}

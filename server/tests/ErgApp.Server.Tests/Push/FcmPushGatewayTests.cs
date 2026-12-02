using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using ErgApp.Server.Application.Push;
using ErgApp.Server.Domain.Inbox;
using ErgApp.Server.Infrastructure.Push;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Tests.Push;

public sealed class FcmPushGatewayTests
{
    private static readonly PushMessage s_message = new("Thre3ways", "Nuevo WOD: «Fran»", "1:abc", new Dictionary<string, string> { ["kind"] = "1" });

    [Fact]
    public void AServiceAccountKey_IsRead_AndItsRequestsAreSignedWithIt()
    {
        using RSA key = RSA.Create(2048);
        using FirebaseServiceAccount account = FirebaseServiceAccount.TryRead(Key("thre3ways-app", key), out string? problem)!;

        string assertion = account.Assertion(new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero), "https://oauth2.googleapis.com/token", "https://www.googleapis.com/auth/firebase.messaging");
        string[] parts = assertion.Split('.');
        using JsonDocument claims = JsonDocument.Parse(FromBase64Url(parts[1]));

        Assert.Null(problem);
        Assert.Equal("thre3ways-app", account.ProjectId);
        Assert.True(key.VerifyData(Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), FromBase64Url(parts[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        Assert.Equal("https://www.googleapis.com/auth/firebase.messaging", claims.RootElement.GetProperty("scope").GetString());
        Assert.Equal(3600, claims.RootElement.GetProperty("exp").GetInt64() - claims.RootElement.GetProperty("iat").GetInt64());
    }

    [Theory]
    [InlineData("../otro")]
    [InlineData("Proyecto")]
    [InlineData("a/b")]
    [InlineData("x")]
    public void AProjectThatDoesNotLookLikeOne_IsRefused_BecauseItGoesIntoTheAddress(string project)
    {
        using RSA key = RSA.Create(2048);

        Assert.Null(FirebaseServiceAccount.TryRead(Key(project, key), out string? problem));
        Assert.NotNull(problem);
    }

    [Fact]
    public void SomethingThatIsNotAKey_IsRefused_WithoutSayingWhatItHeld()
    {
        Assert.Null(FirebaseServiceAccount.TryRead("""{"type":"service_account","project_id":"thre3ways-app","client_email":"a@b.c","private_key":"secreto"}""", out string? notRsa));
        Assert.Null(FirebaseServiceAccount.TryRead("no es json", out string? notJson));
        Assert.DoesNotContain("secreto", notRsa, StringComparison.Ordinal);
        Assert.NotNull(notJson);
    }

    [Fact]
    public void WithoutAnAccount_PushesAreOff()
    {
        using FcmPushGateway gateway = Gateway(new PushOptions(), new Scripted());

        Assert.False(gateway.IsEnabled);
    }

    [Fact]
    public async Task APush_GoesWithAnAccessToken_TheTokenIsKept_AndAnUnknownPhoneIsGone()
    {
        using RSA key = RSA.Create(2048);
        Scripted firebase = new();
        using FcmPushGateway gateway = Gateway(new PushOptions { ServiceAccountBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(Key("thre3ways-app", key))) }, firebase);

        PushDelivery first = await gateway.SendAsync("telefono-1", PushPlatform.Android, s_message, CancellationToken.None);
        PushDelivery gone = await gateway.SendAsync("desconocido", PushPlatform.Android, s_message, CancellationToken.None);

        Assert.True(gateway.IsEnabled);
        Assert.Equal((PushDelivery.Sent, PushDelivery.Gone), (first, gone));
        Assert.Equal(1, firebase.TokenRequests);
        Assert.Equal("https://fcm.googleapis.com/v1/projects/thre3ways-app/messages:send", firebase.LastSend!.RequestUri!.ToString());
        Assert.Equal("Bearer acceso-corto", firebase.LastAuthorization);
        JsonNode body = JsonNode.Parse(firebase.LastBody!)!;
        Assert.Equal("desconocido", (string?)body["message"]!["token"]);
        Assert.Equal("1:abc", (string?)body["message"]!["android"]!["notification"]!["tag"]);
        Assert.Equal("1", (string?)body["message"]!["data"]!["kind"]);
    }

    private static FcmPushGateway Gateway(PushOptions options, Scripted firebase)
        => new(Options.Create(options), new Factory(firebase), TimeProvider.System, NullLogger<FcmPushGateway>.Instance);

    private static string Key(string project, RSA key) => JsonSerializer.Serialize(new Dictionary<string, string>
    {
        ["type"] = "service_account",
        ["project_id"] = project,
        ["private_key_id"] = "k1",
        ["private_key"] = key.ExportPkcs8PrivateKeyPem(),
        ["client_email"] = "push@thre3ways-app.iam.gserviceaccount.com",
        ["token_uri"] = "https://oauth2.googleapis.com/token",
    });

    private static byte[] FromBase64Url(string text)
    {
        string padded = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(padded.PadRight(padded.Length + ((4 - (padded.Length % 4)) % 4), '='));
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class Scripted : HttpMessageHandler
    {
        public int TokenRequests { get; private set; }

        public HttpRequestMessage? LastSend { get; private set; }

        public string? LastAuthorization { get; private set; }

        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.Host == "oauth2.googleapis.com")
            {
                TokenRequests++;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"access_token":"acceso-corto","expires_in":3599,"token_type":"Bearer"}""") };
            }

            LastSend = request;
            LastAuthorization = request.Headers.Authorization?.ToString();
            LastBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return LastBody.Contains("desconocido", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"error":{"status":"NOT_FOUND","details":[{"errorCode":"UNREGISTERED"}]}}""") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"name":"projects/thre3ways-app/messages/1"}""") };
        }
    }
}

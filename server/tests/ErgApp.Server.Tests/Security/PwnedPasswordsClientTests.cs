using System.Net;
using System.Security.Cryptography;
using System.Text;

using ErgApp.Server.Infrastructure.Security;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ErgApp.Server.Tests.Security;

public sealed class PwnedPasswordsClientTests
{
    [Fact]
    public async Task OnlyTheFirstFiveCharactersOfTheHashLeaveTheServer_AndALeakedSuffixMeansBreached()
    {
        string hash = Sha1("password123");
        StubHandler handler = new(_ => $"0000000000000000000000000000000000A:3\r\n{hash[5..]}:42\r\n");

        bool breached = await Client(handler).IsBreachedAsync("password123", CancellationToken.None);

        Assert.True(breached);
        Assert.Equal($"/range/{hash[..5]}", handler.LastRequest!.RequestUri!.AbsolutePath);
        Assert.Equal("true", Assert.Single(handler.LastRequest.Headers.GetValues("Add-Padding")));
    }

    [Fact]
    public async Task APaddingLineWithZeroCount_IsNotALeak()
    {
        string hash = Sha1("password123");

        Assert.False(await Client(new StubHandler(_ => $"{hash[5..]}:0\r\n")).IsBreachedAsync("password123", CancellationToken.None));
    }

    [Fact]
    public async Task WhenTheServiceCannotBeReached_ThePasswordIsNotRefusedForIt()
    {
        Assert.False(await Client(new StubHandler(_ => throw new HttpRequestException("down"))).IsBreachedAsync("password123", CancellationToken.None));
    }

    [Fact]
    public async Task SwitchedOff_AsksNobody()
    {
        StubHandler handler = new(_ => string.Empty);

        await Client(handler, enabled: false).IsBreachedAsync("password123", CancellationToken.None);

        Assert.Null(handler.LastRequest);
    }

    private static PwnedPasswordsClient Client(StubHandler handler, bool enabled = true)
        => new(new HttpClient(handler), Options.Create(new BreachedPasswordOptions { Enabled = enabled }), NullLogger<PwnedPasswordsClient>.Instance);

#pragma warning disable CA5350
    private static string Sha1(string text) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(text)));
#pragma warning restore CA5350

    private sealed class StubHandler(Func<HttpRequestMessage, string> answer) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer(request)) });
        }
    }
}

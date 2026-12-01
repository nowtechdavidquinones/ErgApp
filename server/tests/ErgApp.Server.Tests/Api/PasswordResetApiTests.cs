using System.Net;
using System.Net.Http.Json;

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Server.Application.Notifications;
using ErgApp.Server.Tests.Notifications;

namespace ErgApp.Server.Tests.Api;

public sealed class PasswordResetApiTests
{
    [Fact]
    public async Task ForgotPassword_AnswersTheSameForAnyEmail_AndTheCodeFromTheEmailSetsANewPassword()
    {
        using ServerFactory server = new();
        await server.BoxWithAdminAsync("Box", "admin@box.com");
        using HttpClient client = server.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-GB,en;q=0.9");

        HttpResponseMessage known = await client.PostAsJsonAsync("/v1/auth/forgot-password", new ForgotPasswordRequest("admin@box.com"), ContractsJsonContext.Default.ForgotPasswordRequest);
        HttpResponseMessage unknown = await client.PostAsJsonAsync("/v1/auth/forgot-password", new ForgotPasswordRequest("nadie@box.com"), ContractsJsonContext.Default.ForgotPasswordRequest);
        Delivered email = await server.Inbox.WaitForAsync("admin@box.com", NotificationKinds.PasswordResetCode);

        Assert.Equal((HttpStatusCode.Accepted, HttpStatusCode.Accepted), (known.StatusCode, unknown.StatusCode));
        Assert.Equal(await known.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        Assert.Equal("Your code to change your password", email.Subject);

        HttpResponseMessage wrong = await client.PostAsJsonAsync("/v1/auth/reset-password", new ResetPasswordRequest("admin@box.com", "0000 0000", "otra-contraseña-larga"), ContractsJsonContext.Default.ResetPasswordRequest);
        HttpResponseMessage right = await client.PostAsJsonAsync("/v1/auth/reset-password", new ResetPasswordRequest("admin@box.com", TestInbox.CodeIn(email), "otra-contraseña-larga"), ContractsJsonContext.Default.ResetPasswordRequest);

        Assert.Equal(ErrorCodes.InvalidCode, await ApiClient.CodeOfAsync(wrong));
        Assert.Equal(HttpStatusCode.NoContent, right.StatusCode);
        Assert.False((await client.SignInAsync("admin@box.com", "otra-contraseña-larga", server)).MustChangePassword);
        await server.Inbox.WaitForAsync("admin@box.com", NotificationKinds.PasswordChanged);
    }
}

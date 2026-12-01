using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Infrastructure.Persistence;

namespace ErgApp.Server.Api.Commands;

/// <summary>
/// Things only whoever runs the server can do, from its console. Creating a box is one of them: there is no endpoint
/// for it, so it cannot be done from outside.
/// </summary>
internal static class ServerCommands
{
    public const string CreateBox = "create-box";

    public static bool IsCommand(string[] args) => args.Length > 0 && args[0] == CreateBox;

    public static async Task<int> RunAsync(WebApplication app, string[] args, TextWriter output)
    {
        if (args.Length != 4)
        {
            await output.WriteLineAsync("Usage: create-box \"<box name>\" <admin email> \"<admin name>\"");
            return 2;
        }

        await DatabaseInitializer.InitializeAsync(app.Services, CancellationToken.None);
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        Outcome<CreatedBox> outcome = await scope.ServiceProvider.GetRequiredService<CreateBoxWithAdmin>()
            .ExecuteAsync(args[1], args[2], args[3], CancellationToken.None);
        if (!outcome.Succeeded)
        {
            await output.WriteLineAsync($"Not created: {outcome.Error}.");
            return 1;
        }

        CreatedBox box = outcome.Value!;
        await output.WriteLineAsync($"Box \"{box.Name}\" created ({box.BoxId}). Admin: {box.AdminEmail}.");
        await output.WriteLineAsync(box.TemporaryPassword is null
            ? "The admin already had an account and keeps their password."
            : $"Temporary password, shown only now: {box.TemporaryPassword}. It must be changed on first sign-in.");
        return 0;
    }
}

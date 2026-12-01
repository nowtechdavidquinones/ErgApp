using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Api.Hosting;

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
            await output.WriteLineAsync("Usage: create-box \"<box name>\" <manager email> \"<manager name>\"");
            return 2;
        }

        await StartupTasks.RunAsync(app.Services, output, CancellationToken.None);
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        Outcome<CreatedBox> outcome = await scope.ServiceProvider.GetRequiredService<CreateBoxWithManager>()
            .ExecuteAsync(args[1], args[2], args[3], null, "from the server console", CancellationToken.None);
        if (!outcome.Succeeded)
        {
            await output.WriteLineAsync($"Not created: {outcome.Error}.");
            return 1;
        }

        CreatedBox box = outcome.Value!;
        await output.WriteLineAsync($"Box \"{box.Name}\" created ({box.BoxId}). Manager: {box.ManagerEmail}.");
        await output.WriteLineAsync(box.TemporaryPassword is null
            ? "The manager already had an account and keeps their password."
            : $"Temporary password, shown only now: {box.TemporaryPassword}. It must be changed on first sign-in.");
        return 0;
    }
}

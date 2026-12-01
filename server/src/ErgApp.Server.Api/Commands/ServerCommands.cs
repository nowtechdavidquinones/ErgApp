using ErgApp.Server.Api.Hosting;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Application.Boxes;
using ErgApp.Server.Application.Rescue;

namespace ErgApp.Server.Api.Commands;

/// <summary>
/// The total rescue, for whoever runs the server, from its console: there is no endpoint for any of these, so they
/// cannot be done from outside. Day-to-day management is done in the app; these are for when nobody can.
/// Temporary passwords are written to the console only, never to the logs.
/// </summary>
internal static class ServerCommands
{
    private static readonly Dictionary<string, (int Minimum, int Maximum, string Usage, Func<ConsoleRescue, string[], TextWriter, Task<int>> Run)> s_commands = new(StringComparer.Ordinal)
    {
        ["create-box"] = (3, 4, "create-box \"<box name>\" <manager email> [\"<manager name>\"]", CreateBoxAsync),
        ["reset-password"] = (2, 2, "reset-password <email>", ResetPasswordAsync),
        ["unblock"] = (2, 2, "unblock <email>", UnblockAsync),
        ["make-platform-admin"] = (2, 3, "make-platform-admin <email> [\"<name>\"]", MakePlatformAdminAsync),
        ["reactivate-box"] = (2, 2, "reactivate-box <box id>", ReactivateBoxAsync),
    };

    public static bool IsCommand(string[] args) => args.Length > 0 && s_commands.ContainsKey(args[0]);

    public static async Task<int> RunAsync(WebApplication app, string[] args, TextWriter output)
    {
        var command = s_commands[args[0]];
        if (args.Length < command.Minimum || args.Length > command.Maximum)
        {
            await output.WriteLineAsync($"Usage: {command.Usage}");
            return 2;
        }

        await StartupTasks.RunAsync(app.Services, output, CancellationToken.None);
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        return await command.Run(scope.ServiceProvider.GetRequiredService<ConsoleRescue>(), args, output);
    }

    private static async Task<int> CreateBoxAsync(ConsoleRescue rescue, string[] args, TextWriter output)
    {
        Outcome<CreatedBox> outcome = await rescue.CreateBoxAsync(args[1], args[2], args.ElementAtOrDefault(3), CancellationToken.None);
        if (!await SucceededAsync(outcome.Error, output))
        {
            return 1;
        }

        await output.WriteLineAsync($"Box \"{outcome.Value!.Name}\" created ({outcome.Value.BoxId}). Manager: {outcome.Value.ManagerEmail}.");
        await TemporaryPasswordAsync(outcome.Value.TemporaryPassword, output);
        return 0;
    }

    private static async Task<int> ResetPasswordAsync(ConsoleRescue rescue, string[] args, TextWriter output)
    {
        Outcome<string> outcome = await rescue.ResetPasswordAsync(args[1], CancellationToken.None);
        if (!await SucceededAsync(outcome.Error, output))
        {
            return 1;
        }

        await output.WriteLineAsync($"Password of {args[1]} reset; all its sessions are closed.");
        await TemporaryPasswordAsync(outcome.Value, output);
        return 0;
    }

    private static async Task<int> UnblockAsync(ConsoleRescue rescue, string[] args, TextWriter output)
    {
        Outcome<bool> outcome = await rescue.UnblockAsync(args[1], CancellationToken.None);
        if (!await SucceededAsync(outcome.Error, output))
        {
            return 1;
        }

        await output.WriteLineAsync($"{args[1]} can sign in again.");
        return 0;
    }

    private static async Task<int> MakePlatformAdminAsync(ConsoleRescue rescue, string[] args, TextWriter output)
    {
        Outcome<NewOrExisting> outcome = await rescue.MakePlatformAdminAsync(args[1], args.ElementAtOrDefault(2), CancellationToken.None);
        if (!await SucceededAsync(outcome.Error, output))
        {
            return 1;
        }

        await output.WriteLineAsync($"{outcome.Value!.Account.Email} is a platform admin.");
        await TemporaryPasswordAsync(outcome.Value.TemporaryPassword, output);
        return 0;
    }

    private static async Task<int> ReactivateBoxAsync(ConsoleRescue rescue, string[] args, TextWriter output)
    {
        if (!Guid.TryParse(args[1], out Guid boxId))
        {
            await output.WriteLineAsync("The box id is not valid.");
            return 2;
        }

        Outcome<string> outcome = await rescue.ReactivateBoxAsync(boxId, CancellationToken.None);
        if (!await SucceededAsync(outcome.Error, output))
        {
            return 1;
        }

        await output.WriteLineAsync($"Box \"{outcome.Value}\" reactivated.");
        return 0;
    }

    private static async Task<bool> SucceededAsync(AccountError? error, TextWriter output)
    {
        if (error is null)
        {
            return true;
        }

        await output.WriteLineAsync($"Not done: {error}.");
        return false;
    }

    private static Task TemporaryPasswordAsync(string? password, TextWriter output)
        => output.WriteLineAsync(password is null
            ? "The account already existed and keeps its password."
            : $"Temporary password, shown only now: {password}. It must be changed at the first sign-in.");
}

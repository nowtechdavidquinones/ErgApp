using ErgApp.Server.Api.Commands;
using ErgApp.Server.Api.Hosting;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.ConfigureServer();

WebApplication app = builder.Build();
if (ServerCommands.IsCommand(args))
{
    return await ServerCommands.RunAsync(app, args, Console.Out);
}

await StartupTasks.RunAsync(app.Services, Console.Out, app.Lifetime.ApplicationStopping);
app.UseServer();
await app.RunAsync();
return 0;

/// <summary>The entry point, visible to the tests that start the whole server in memory.</summary>
public partial class Program;

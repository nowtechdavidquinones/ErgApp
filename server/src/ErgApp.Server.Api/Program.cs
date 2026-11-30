using ErgApp.Server.Api.Hosting;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.ConfigureServer();

WebApplication app = builder.Build();
app.UseServer();
await app.RunAsync();

/// <summary>The entry point, visible to the tests that start the whole server in memory.</summary>
public partial class Program;

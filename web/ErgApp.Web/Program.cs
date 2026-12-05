using System.Net.Http.Json;

using ErgApp.Web;
using ErgApp.Web.Services;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.JSInterop;

WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Where the API is comes from config.json, which the web's container writes from its environment.
using HttpClient local = new() { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) };
ConfigFile config = await local.GetFromJsonAsync<ConfigFile>("config.json") ?? throw new InvalidOperationException("config.json is missing.");
Uri api = new(config.Api.TrimEnd('/') + "/", UriKind.Absolute);

builder.Services.AddSingleton(new WebConfig(api));
builder.Services.AddSingleton<Session>();
builder.Services.AddSingleton(services => new Api(new HttpClient { BaseAddress = api, Timeout = TimeSpan.FromSeconds(20) }, services.GetRequiredService<Session>()));
builder.Services.AddTransient<ErgApp.Web.Features.Live.LiveDesk>();
builder.Services.AddTransient<ErgApp.Web.Features.Wods.WeekPlanner>();
builder.Services.AddTransient<ErgApp.Web.Features.Wods.RankingBoard>();
builder.Services.AddTransient<ErgApp.Web.Features.Results.ReviewDesk>();
builder.Services.AddTransient<ErgApp.Web.Features.Results.BoxResultsBook>();
builder.Services.AddTransient<ErgApp.Web.Features.Challenges.ChallengesDesk>();
builder.Services.AddTransient<ErgApp.Web.Features.Announcements.AnnouncementsDesk>();
builder.Services.AddTransient<ErgApp.Web.Features.Stats.StatsDesk>();
builder.Services.AddTransient<ErgApp.Web.Features.Plans.PlansDesk>();
builder.Services.AddTransient<ErgApp.Web.Features.Box.MembersDesk>();
builder.Services.AddTransient<ErgApp.Web.Features.Box.BoxSettings>();
builder.Services.AddTransient<ErgApp.Web.Features.Platform.PlatformDesk>();
builder.Services.AddTransient<ErgApp.Web.Features.Platform.GlobalEventsDesk>();
builder.Services.AddTransient<ErgApp.Web.Features.Platform.BackupForm>();

// The language is set before the panel starts, so its texts, dates and numbers come out in it from the first screen.
WebAssemblyHost host = builder.Build();
IJSRuntime browser = host.Services.GetRequiredService<IJSRuntime>();
string language = Language.Of(await browser.InvokeAsync<string?>("splitbox.language"));
Language.Apply(language);
await browser.InvokeVoidAsync("splitbox.markLanguage", language);
await host.RunAsync();

internal sealed record ConfigFile(string Api);

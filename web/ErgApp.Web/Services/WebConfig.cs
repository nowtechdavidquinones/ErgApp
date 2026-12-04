namespace ErgApp.Web.Services;

/// <summary>Where the API is: written in config.json by the web's container from its environment, never typed by anyone.</summary>
public sealed record WebConfig(Uri Api);

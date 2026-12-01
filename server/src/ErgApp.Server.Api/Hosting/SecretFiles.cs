using ErgApp.Server.Application.Setup;

using Microsoft.Extensions.Options;

namespace ErgApp.Server.Api.Hosting;

/// <summary>Passwords given as files (Docker secrets, systemd credentials, a file only the service can read) are read here, at the edge.</summary>
internal sealed class SecretFiles : IPostConfigureOptions<BootstrapOptions>
{
    public void PostConfigure(string? name, BootstrapOptions options)
    {
        Read(options.PlatformAdmin);
        Read(options.Box.Admin);
    }

    private static void Read(BootstrapAccount account)
    {
        if (string.IsNullOrEmpty(account.Password) && !string.IsNullOrWhiteSpace(account.PasswordFile))
        {
            account.Password = File.ReadAllText(account.PasswordFile).TrimEnd('\r', '\n');
        }
    }
}

using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Platform;
using ErgApp.Web.Resources;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Platform;

/// <summary>
/// Where the daily encrypted copies of the database go, as in the app: WebDAV, S3 or SFTP. The saved password is never
/// shown; left empty, the one there was stays. Saving asks for a reason, recorded by the server.
/// </summary>
public sealed class BackupForm(Api api, Session session) : Desk
{
    public BackupSettingsResponse? Current { get; private set; }

    public bool Enabled { get; set; }

    public string Destination { get; set; } = BackupDestinations.WebDav;

    public string Address { get; set; } = string.Empty;

    public string User { get; set; } = string.Empty;

    public string Secret { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;

    public string Region { get; set; } = string.Empty;

    public string KeepDays { get; set; } = "30";

    public string Reason { get; set; } = string.Empty;

    public bool IsAdmin => session.IsPlatformAdmin;

    public Task LoadAsync() => !IsAdmin ? Task.CompletedTask : RunAsync(async () =>
    {
        Current = await api.GetAsync("v1/platform/backup", ContractsJsonContext.Default.BackupSettingsResponse);
        if (Current is not null)
        {
            Enabled = Current.Enabled;
            Destination = Current.Destination;
            Address = Current.Address ?? string.Empty;
            User = Current.User ?? string.Empty;
            Path = Current.Path ?? string.Empty;
            Region = Current.Region ?? string.Empty;
            KeepDays = Current.KeepDays.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Secret = string.Empty;
        }
    });

    public async Task SaveAsync()
    {
        if (!int.TryParse(KeepDays.Trim(), out int days) || days < 1)
        {
            Refuse(WebTexts.BackupBadDays);
            return;
        }

        if (Reason.Trim().Length == 0)
        {
            Refuse(WebTexts.PlatformReasonRequired);
            return;
        }

        BackupSettingsRequest request = new(Enabled, Destination, Blank(Address), Blank(User), Blank(Secret), Blank(Path), Blank(Region), days, Reason.Trim());
        if (await RunAsync(async () => Current = await api.SendAsync(HttpMethod.Put, "v1/platform/backup", request, ContractsJsonContext.Default.BackupSettingsRequest, ContractsJsonContext.Default.BackupSettingsResponse)))
        {
            Secret = Reason = string.Empty;
            Notice = WebTexts.AdminSaved;
        }
    }

    public string AddressLabel => Destination switch
    {
        BackupDestinations.S3 => WebTexts.BackupAddressS3,
        BackupDestinations.Sftp => WebTexts.BackupAddressSftp,
        _ => WebTexts.BackupAddressWebDav,
    };

    public string UserLabel => Destination == BackupDestinations.S3 ? WebTexts.BackupUserS3 : WebTexts.BackupUser;

    public string SecretLabel => (Destination == BackupDestinations.S3 ? WebTexts.BackupSecretS3 : WebTexts.BackupSecret) + (Current?.HasSecret == true ? WebTexts.BackupSecretKept : string.Empty);

    private static string? Blank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

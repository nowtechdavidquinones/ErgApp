using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Platform;
using ErgApp.Web.Resources;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Platform;

/// <summary>
/// The whole platform, for its admins, as in the app: an account found by email (blocked, its sessions closed, a
/// temporary password), the boxes (created with their manager, a manager named, suspended) and the admins. Every
/// action carries a reason, which the server records; nothing is done without one.
/// </summary>
public sealed class PlatformDesk(Api api, Session session) : Desk
{
    public string Reason { get; set; } = string.Empty;

    public string FindEmail { get; set; } = string.Empty;

    public PlatformAccountResponse? Account { get; private set; }

    public IReadOnlyList<PlatformBoxResponse> Boxes { get; private set; } = [];

    public IReadOnlyList<PlatformAdminResponse> Admins { get; private set; } = [];

    public string NewBoxName { get; set; } = string.Empty;

    public string NewManagerEmail { get; set; } = string.Empty;

    public string NewManagerName { get; set; } = string.Empty;

    public string NewAdminEmail { get; set; } = string.Empty;

    /// <summary>The box a new manager is being named for, with the email typed.</summary>
    public Guid? NamingFor { get; set; }

    public string ManagerEmail { get; set; } = string.Empty;

    /// <summary>A temporary password just given out, and whose; shown once, never stored.</summary>
    public (string For, string Password)? Password { get; private set; }

    public bool IsAdmin => session.IsPlatformAdmin;

    public Task LoadAsync() => !IsAdmin ? Task.CompletedTask : RunAsync(RefreshAsync);

    public async Task FindAsync()
    {
        Account = null;
        await RunAsync(async () => Account = await api.GetAsync($"v1/platform/accounts?email={Uri.EscapeDataString(FindEmail.Trim())}", ContractsJsonContext.Default.PlatformAccountResponse));
        if (Problem == WebTexts.ProblemNotFound)
        {
            Problem = WebTexts.PlatformNotFound;
        }
    }

    public Task BlockAsync(bool block) => WithReason(async reason =>
    {
        await Action($"v1/platform/accounts/{Account!.Id}/{(block ? "block" : "unblock")}", reason);
        Account = Account with { IsBlocked = block };
    });

    public Task CloseSessionsAsync() => WithReason(async reason =>
    {
        await Action($"v1/platform/accounts/{Account!.Id}/revoke-sessions", reason);
        Notice = WebTexts.PlatformSessionsClosed;
    });

    public Task ResetPasswordAsync() => WithReason(async reason =>
    {
        TemporaryPasswordResponse? reset = await api.SendAsync(HttpMethod.Post, $"v1/platform/accounts/{Account!.Id}/reset-password", new PlatformActionRequest(reason), ContractsJsonContext.Default.PlatformActionRequest, ContractsJsonContext.Default.TemporaryPasswordResponse);
        Password = reset is null ? null : (Account.Email, reset.TemporaryPassword);
    });

    public Task CreateBoxAsync() => WithReason(async reason =>
    {
        CreatedPlatformBoxResponse? created = await api.SendAsync(HttpMethod.Post, "v1/platform/boxes",
            new CreatePlatformBoxRequest(NewBoxName.Trim(), NewManagerEmail.Trim(), string.IsNullOrWhiteSpace(NewManagerName) ? null : NewManagerName.Trim(), reason),
            ContractsJsonContext.Default.CreatePlatformBoxRequest, ContractsJsonContext.Default.CreatedPlatformBoxResponse);
        ShowManager(created?.ManagerEmail, created?.TemporaryPassword);
        NewBoxName = NewManagerEmail = NewManagerName = string.Empty;
        await RefreshAsync();
    });

    public Task NameManagerAsync(PlatformBoxResponse box)
    {
        ArgumentNullException.ThrowIfNull(box);
        return WithReason(async reason =>
        {
            AssignedManagerResponse? named = await api.SendAsync(HttpMethod.Post, $"v1/platform/boxes/{box.Id}/managers",
                new AssignManagerRequest(ManagerEmail.Trim(), null, reason), ContractsJsonContext.Default.AssignManagerRequest, ContractsJsonContext.Default.AssignedManagerResponse);
            ShowManager(named?.Email, named?.TemporaryPassword);
            NamingFor = null;
            ManagerEmail = string.Empty;
            await RefreshAsync();
        });
    }

    public Task SuspendBoxAsync(PlatformBoxResponse box)
    {
        ArgumentNullException.ThrowIfNull(box);
        return WithReason(async reason =>
        {
            await Action($"v1/platform/boxes/{box.Id}/{(box.IsSuspended ? "reactivate" : "suspend")}", reason);
            await RefreshAsync();
        });
    }

    public Task GrantAdminAsync() => WithReason(async reason =>
    {
        await api.SendAsync(HttpMethod.Post, "v1/platform/admins", new GrantPlatformAdminRequest(NewAdminEmail.Trim(), reason), ContractsJsonContext.Default.GrantPlatformAdminRequest);
        NewAdminEmail = string.Empty;
        await RefreshAsync();
    });

    public Task RevokeAdminAsync(PlatformAdminResponse admin)
    {
        ArgumentNullException.ThrowIfNull(admin);
        return WithReason(async reason =>
        {
            await Action($"v1/platform/admins/{admin.Id}/revoke", reason);
            await RefreshAsync();
        });
    }

    public void ForgetPassword() => Password = null;

    /// <summary>Every action needs its reason first; it is sent with it and recorded.</summary>
    private async Task WithReason(Func<string, Task> action)
    {
        string reason = Reason.Trim();
        if (reason.Length == 0)
        {
            Refuse(WebTexts.PlatformReasonRequired);
            return;
        }

        if (await RunAsync(() => action(reason)))
        {
            Reason = string.Empty;
        }
    }

    private Task Action(string path, string reason)
        => api.SendAsync(HttpMethod.Post, path, new PlatformActionRequest(reason), ContractsJsonContext.Default.PlatformActionRequest);

    private void ShowManager(string? email, string? password)
    {
        if (password is not null)
        {
            Password = (email ?? string.Empty, password);
        }
        else if (email is not null)
        {
            Notice = Text.Format(WebTexts.PlatformExistingManager, email);
        }
    }

    private async Task RefreshAsync()
    {
        Boxes = [.. (await api.GetAsync("v1/platform/boxes", ContractsJsonContext.Default.IReadOnlyListPlatformBoxResponse) ?? []).OrderBy(box => box.Name, StringComparer.CurrentCulture)];
        Admins = [.. (await api.GetAsync("v1/platform/admins", ContractsJsonContext.Default.IReadOnlyListPlatformAdminResponse) ?? []).OrderBy(admin => admin.Email, StringComparer.OrdinalIgnoreCase)];
    }
}

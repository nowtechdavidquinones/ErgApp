using ErgApp.Contracts.V1;
using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Web.Resources;
using ErgApp.Web.Services;

namespace ErgApp.Web.Features.Box;

/// <summary>
/// The box's people, for those who manage it, as in the app: the code athletes use to ask to join and those waiting
/// to be accepted, a search with filters, and each person's roles, suspension, password and removal. Someone added by
/// hand without an account gets a temporary password, shown once here and never kept. The server keeps the box from
/// being left without a manager.
/// </summary>
public sealed class MembersDesk(Api api, Session session) : Desk
{
    public const string All = "all";
    public const string Coaches = "coaches";
    public const string Managers = "managers";
    public const string Suspended = "suspended";

    private List<MemberResponse> _members = [];

    public string? JoinCode { get; private set; }

    public string Search { get; set; } = string.Empty;

    public string Filter { get; set; } = All;

    public string NewEmail { get; set; } = string.Empty;

    public string NewName { get; set; } = string.Empty;

    public bool NewIsCoach { get; set; }

    public bool NewCanManage { get; set; }

    /// <summary>A temporary password just given out, and whose; shown once, never stored.</summary>
    public (string For, string Password)? Password { get; private set; }

    /// <summary>The action waiting for the manager to confirm: what and on whom.</summary>
    public (string Action, Guid UserId)? Confirming { get; set; }

    public bool CanManage => session.Box is not null && session.CanManage;

    public int Count => _members.Count(member => !member.IsPending);

    /// <summary>Asked to join with the box's code, waiting for a manager.</summary>
    public IReadOnlyList<MemberResponse> Requests => [.. _members.Where(member => member.IsPending).OrderBy(member => member.JoinedAt)];

    /// <summary>The members that match the search and the filter.</summary>
    public IReadOnlyList<MemberResponse> Shown => [.. _members
        .Where(member => !member.IsPending)
        .Where(member => Filter switch
        {
            Coaches => member.IsCoach,
            Managers => member.CanManage,
            Suspended => member.IsSuspended,
            _ => true,
        })
        .Where(member => Search.Trim().Length == 0
            || member.DisplayName.Contains(Search.Trim(), StringComparison.CurrentCultureIgnoreCase)
            || (member.Email?.Contains(Search.Trim(), StringComparison.OrdinalIgnoreCase) ?? false))
        .OrderBy(member => member.DisplayName, StringComparer.CurrentCulture)];

    /// <summary>The join code as it is read out: ABCD-2345.</summary>
    public string? JoinCodeText => JoinCode is string code && code.Length > 4 ? $"{code[..4]}-{code[4..]}" : JoinCode;

    public bool IsMe(Guid userId) => userId == session.Account?.Id;

    private string Base => $"v1/boxes/{session.Box!.BoxId}";

    public Task LoadAsync() => !CanManage ? Task.CompletedTask : RunAsync(async () =>
    {
        await RefreshAsync();
        JoinCode = (await api.GetAsync($"{Base}/join-code", ContractsJsonContext.Default.JoinCodeResponse))?.Code;
    });

    /// <summary>A new code: joining opens, or the old one (shared too widely) stops working.</summary>
    public Task NewCodeAsync() => Act(async () => JoinCode = (await api.SendAsync<object, JoinCodeResponse>(HttpMethod.Post, $"{Base}/join-code", null, null, ContractsJsonContext.Default.JoinCodeResponse))?.Code);

    public Task CloseCodeAsync() => Act(async () =>
    {
        await api.SendAsync(HttpMethod.Delete, $"{Base}/join-code");
        JoinCode = null;
    });

    public Task AcceptAsync(Guid userId) => Act(async () =>
    {
        await api.SendAsync(HttpMethod.Post, $"{Base}/members/{userId}/accept");
        await RefreshAsync();
    });

    public async Task AddAsync()
    {
        string email = NewEmail.Trim();
        string? name = string.IsNullOrWhiteSpace(NewName) ? null : NewName.Trim();
        CreatedMemberResponse? added = null;
        if (await RunAsync(async () => added = await api.SendAsync(HttpMethod.Post, $"{Base}/members", new CreateMemberRequest(email, name, NewCanManage, NewIsCoach), ContractsJsonContext.Default.CreateMemberRequest, ContractsJsonContext.Default.CreatedMemberResponse)))
        {
            NewEmail = NewName = string.Empty;
            NewIsCoach = NewCanManage = false;
            if (added?.TemporaryPassword is string password)
            {
                Password = (added.Email, password);
            }
            else
            {
                Notice = WebTexts.AdminExistingAccountAdded;
            }

            await RunAsync(RefreshAsync);
        }
    }

    public Task ChangeRolesAsync(MemberResponse member, bool canManage, bool isCoach)
    {
        ArgumentNullException.ThrowIfNull(member);
        return Act(async () =>
        {
            await api.SendAsync(HttpMethod.Put, $"{Base}/members/{member.UserId}/permissions", new ChangePermissionsRequest(canManage, isCoach), ContractsJsonContext.Default.ChangePermissionsRequest);
            await RefreshAsync();
        });
    }

    public Task SuspendAsync(MemberResponse member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return Act(async () =>
        {
            await api.SendAsync(HttpMethod.Post, $"{Base}/members/{member.UserId}/{(member.IsSuspended ? "reactivate" : "suspend")}");
            await RefreshAsync();
        });
    }

    public Task ResetPasswordAsync(MemberResponse member)
    {
        ArgumentNullException.ThrowIfNull(member);
        return Act(async () =>
        {
            TemporaryPasswordResponse? reset = await api.SendAsync<object, TemporaryPasswordResponse>(HttpMethod.Post, $"{Base}/members/{member.UserId}/reset-password", null, null, ContractsJsonContext.Default.TemporaryPasswordResponse);
            if (reset is not null)
            {
                Password = (member.Email ?? member.DisplayName, reset.TemporaryPassword);
            }
        });
    }

    /// <summary>Takes someone out of the box (or turns down their request to join); their results stay theirs.</summary>
    public Task RemoveAsync(Guid userId) => Act(async () =>
    {
        await api.SendAsync(HttpMethod.Delete, $"{Base}/members/{userId}");
        await RefreshAsync();
    });

    public void ForgetPassword() => Password = null;

    private async Task Act(Func<Task> action)
    {
        Confirming = null;
        await RunAsync(action);
    }

    private async Task RefreshAsync()
        => _members = [.. await api.GetAsync($"{Base}/members", ContractsJsonContext.Default.IReadOnlyListMemberResponse) ?? []];
}

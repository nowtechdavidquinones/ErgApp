using System.Security.Cryptography;

using ErgApp.Server.Application.Abstractions;
using ErgApp.Server.Application.Accounts;
using ErgApp.Server.Domain.Accounts;
using ErgApp.Server.Domain.Auditing;

namespace ErgApp.Server.Application.Boxes;

/// <summary>
/// Joining a box with the code its managers share, instead of a manager creating every account: the athlete makes
/// their own account (or uses the one they have) and waits, without access, until a manager accepts them. Only
/// managers see, change or close the code; a wrong or closed code is simply not found, never a hint about boxes.
/// </summary>
public sealed class BoxJoining(
    IAccountStore store,
    BoxAccess access,
    IPasswordHasher hasher,
    PasswordPolicy policy,
    SessionStarter sessions,
    TimeProvider timeProvider)
{
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    /// <summary>The box's code, or null while joining with a code is closed.</summary>
    public async Task<Outcome<string?>> CodeAsync(Caller caller, Guid boxId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> manager = await access.RequireAsync(caller, boxId, BoxPermissions.Manage, cancellationToken);
        return manager.Succeeded ? Outcome.Success(manager.Value!.Box.JoinCode) : Outcome.Fail<string?>(manager.Error!.Value);
    }

    /// <summary>A new code: joining opens, or the old code (shared too widely) stops working.</summary>
    public async Task<Outcome<string>> NewCodeAsync(Caller caller, Guid boxId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> manager = await access.RequireAsync(caller, boxId, BoxPermissions.Manage, cancellationToken);
        if (!manager.Succeeded)
        {
            return Outcome.Fail<string>(manager.Error!.Value);
        }

        string code = await FreeCodeAsync(cancellationToken);
        manager.Value!.Box.OpenJoining(code);
        Audit(caller, boxId, "join_code_changed", null);
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(code);
    }

    public async Task<Outcome<bool>> CloseAsync(Caller caller, Guid boxId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> manager = await access.RequireAsync(caller, boxId, BoxPermissions.Manage, cancellationToken);
        if (!manager.Succeeded)
        {
            return Outcome.Fail<bool>(manager.Error!.Value);
        }

        manager.Value!.Box.CloseJoining();
        Audit(caller, boxId, "join_code_closed", null);
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>A manager lets someone waiting in: from now on they are an athlete of the box.</summary>
    public async Task<Outcome<bool>> AcceptAsync(Caller caller, Guid boxId, Guid userId, CancellationToken cancellationToken)
    {
        Outcome<BoxCaller> manager = await access.RequireAsync(caller, boxId, BoxPermissions.Manage, cancellationToken);
        if (!manager.Succeeded)
        {
            return Outcome.Fail<bool>(manager.Error!.Value);
        }

        Membership? waiting = await store.FindMembershipAsync(boxId, userId, cancellationToken);
        if (waiting is not { IsPending: true })
        {
            return Outcome.Fail<bool>(waiting is null ? AccountError.NotFound : AccountError.NotPending);
        }

        waiting.Accept(timeProvider.GetUtcNow());
        Audit(caller, boxId, "join_accepted", $"user {userId}");
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(true);
    }

    /// <summary>Someone signed in asks to join another box with its code; asking again changes nothing.</summary>
    public async Task<Outcome<JoinedBox>> JoinAsync(Caller caller, string? code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        UserAccount? user = await store.FindUserAsync(caller.UserId, cancellationToken);
        if (user is null)
        {
            return Outcome.Fail<JoinedBox>(AccountError.NotFound);
        }

        if (user.MustChangePassword)
        {
            return Outcome.Fail<JoinedBox>(AccountError.MustChangePassword);
        }

        if (await OpenBoxAsync(code, cancellationToken) is not Box box)
        {
            return Outcome.Fail<JoinedBox>(AccountError.NotFound);
        }

        if (await store.FindMembershipAsync(box.Id, user.Id, cancellationToken) is Membership already)
        {
            return already.IsSuspended
                ? Outcome.Fail<JoinedBox>(AccountError.SuspendedInBox)
                : Outcome.Success(new JoinedBox(box.Id, box.Name, already.IsPending));
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        store.Add(Membership.Request(box.Id, user.Id, now));
        store.Add(AuditEntry.Record(now, "join_requested", user.Id, box.Id, caller.Client.IpAddress, caller.Client.Device));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(new JoinedBox(box.Id, box.Name, IsPending: true));
    }

    /// <summary>
    /// A new account with a box's code: the code is checked first, so nobody makes accounts without one. The person
    /// is signed in at once and waits for a manager of that box; their password is theirs from the start.
    /// </summary>
    public async Task<Outcome<SignedIn>> SignUpAsync(string? code, string? email, string? displayName, string? password, ClientInfo client, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (await OpenBoxAsync(code, cancellationToken) is not Box box)
        {
            return Outcome.Fail<SignedIn>(AccountError.NotFound);
        }

        if (!EmailAddress.TryCreate(email, out EmailAddress? address))
        {
            return Outcome.Fail<SignedIn>(AccountError.InvalidEmail);
        }

        if (string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length > UserAccount.MaximumDisplayNameLength)
        {
            return Outcome.Fail<SignedIn>(AccountError.InvalidName);
        }

        IReadOnlyList<string> problems = await policy.ProblemsAsync(password, cancellationToken);
        if (problems.Count > 0)
        {
            return Outcome.Fail<SignedIn>(AccountError.WeakPassword, problems);
        }

        if (await store.FindUserByEmailAsync(address!, cancellationToken) is not null)
        {
            return Outcome.Fail<SignedIn>(AccountError.EmailTaken);
        }

        DateTimeOffset now = timeProvider.GetUtcNow();
        UserAccount user = UserAccount.Create(address!, displayName, hasher.Hash(password!), now, mustChangePassword: false);
        store.Add(user);
        store.Add(Membership.Request(box.Id, user.Id, now));
        SignedIn signedIn = sessions.Start(user, client.Device);
        store.Add(AuditEntry.Record(now, "registered_with_join_code", user.Id, box.Id, client.IpAddress, client.Device));
        await store.SaveChangesAsync(cancellationToken);
        return Outcome.Success(signedIn);
    }

    /// <summary>The box whose open code this is, when it is not suspended: anything else is not found.</summary>
    private async Task<Box?> OpenBoxAsync(string? code, CancellationToken cancellationToken)
    {
        string normalized = Normalize(code);
        Box? box = normalized.Length == Box.JoinCodeLength ? await store.FindBoxByJoinCodeAsync(normalized, cancellationToken) : null;
        return box is { IsSuspended: false } ? box : null;
    }

    private async Task<string> FreeCodeAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            string code = RandomNumberGenerator.GetString(CodeAlphabet, Box.JoinCodeLength);
            if (await store.FindBoxByJoinCodeAsync(code, cancellationToken) is null)
            {
                return code;
            }
        }
    }

    /// <summary>Codes are read out and typed in: case, spaces and dashes do not matter.</summary>
    private static string Normalize(string? code)
        => new([.. (code ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).Take(Box.JoinCodeLength + 1)]);

    private void Audit(Caller caller, Guid boxId, string action, string? detail)
        => store.Add(AuditEntry.Record(timeProvider.GetUtcNow(), action, caller.UserId, boxId, caller.Client.IpAddress, caller.Client.Device, detail));
}

/// <summary>The box a code was for, and whether the person still waits for a manager there.</summary>
public sealed record JoinedBox(Guid BoxId, string Name, bool IsPending);

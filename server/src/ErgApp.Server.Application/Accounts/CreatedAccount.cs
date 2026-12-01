namespace ErgApp.Server.Application.Accounts;

/// <summary>The account added to a box. The temporary password is shown once to the admin and never kept in clear; none when the person already had an account.</summary>
public sealed record CreatedAccount(Guid UserId, string Email, string? TemporaryPassword);

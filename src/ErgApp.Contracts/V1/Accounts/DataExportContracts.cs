using ErgApp.Contracts.V1.Athletes;
using ErgApp.Contracts.V1.Results;

namespace ErgApp.Contracts.V1.Accounts;

/// <summary>Everything the server keeps about the person, to take away (RGPD).</summary>
public sealed record DataExportResponse(
    ExportedAccountResponse Account,
    AthleteProfileDto? Profile,
    IReadOnlyList<ExportedBoxResponse> Boxes,
    IReadOnlyList<SessionResponse> Sessions,
    IReadOnlyList<ResultResponse> Results,
    DateTimeOffset ExportedAt);

public sealed record ExportedAccountResponse(Guid Id, string Email, string DisplayName, DateTimeOffset CreatedAt);

public sealed record ExportedBoxResponse(Guid BoxId, string Name, bool CanManage, bool IsCoach, bool IsSuspended, DateTimeOffset JoinedAt);

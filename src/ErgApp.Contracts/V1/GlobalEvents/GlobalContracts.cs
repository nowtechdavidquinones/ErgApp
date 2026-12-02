using ErgApp.Contracts.V1.Challenges;
using ErgApp.Contracts.V1.Contests;

namespace ErgApp.Contracts.V1.GlobalEvents;

/// <summary>The WODs and challenges for every box, open or recent, with whether the caller signed up for each.</summary>
public sealed record GlobalEventsResponse(IReadOnlyList<ContestResponse> Wods, IReadOnlyList<ChallengeResponse> Challenges);

/// <summary>A platform admin sets up or changes a global WOD, with the reason for the audit.</summary>
public sealed record GlobalWodRequest(ContestRequest Wod, string Reason);

/// <summary>A platform admin sets up or changes a global challenge, with the reason for the audit.</summary>
public sealed record GlobalChallengeRequest(ChallengeRequest Challenge, string Reason);

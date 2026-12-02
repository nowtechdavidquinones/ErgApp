using System.Text.Json;
using System.Text.Json.Serialization;

using ErgApp.Contracts.V1.Accounts;
using ErgApp.Contracts.V1.Athletes;
using ErgApp.Contracts.V1.Boxes;
using ErgApp.Contracts.V1.Challenges;
using ErgApp.Contracts.V1.Contests;
using ErgApp.Contracts.V1.GlobalEvents;
using ErgApp.Contracts.V1.Inbox;
using ErgApp.Contracts.V1.Platform;
using ErgApp.Contracts.V1.Results;
using ErgApp.Contracts.V1.Wods;

namespace ErgApp.Contracts.V1;

/// <summary>The JSON of the v1 API, generated at compile time, shared by the server and the app.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(SignInRequest))]
[JsonSerializable(typeof(RefreshRequest))]
[JsonSerializable(typeof(RegisterRequest))]
[JsonSerializable(typeof(JoinSignUpRequest))]
[JsonSerializable(typeof(JoinBoxRequest))]
[JsonSerializable(typeof(JoinedBoxResponse))]
[JsonSerializable(typeof(JoinCodeResponse))]
[JsonSerializable(typeof(TokensResponse))]
[JsonSerializable(typeof(RevokeAllSessionsRequest))]
[JsonSerializable(typeof(ChangePasswordRequest))]
[JsonSerializable(typeof(IReadOnlyList<SessionResponse>))]
[JsonSerializable(typeof(AccountResponse))]
[JsonSerializable(typeof(CreateMemberRequest))]
[JsonSerializable(typeof(CreatedMemberResponse))]
[JsonSerializable(typeof(BoxResponse))]
[JsonSerializable(typeof(IReadOnlyList<MemberResponse>))]
[JsonSerializable(typeof(RenameBoxRequest))]
[JsonSerializable(typeof(ChangePermissionsRequest))]
[JsonSerializable(typeof(ChangeTimeZoneRequest))]
[JsonSerializable(typeof(RankingDefaultRequest))]
[JsonSerializable(typeof(AgeGroupsRequest))]
[JsonSerializable(typeof(TemporaryPasswordResponse))]
[JsonSerializable(typeof(ForgotPasswordRequest))]
[JsonSerializable(typeof(DeleteAccountRequest))]
[JsonSerializable(typeof(DataExportResponse))]
[JsonSerializable(typeof(AthleteProfileDto))]
[JsonSerializable(typeof(WodRequest))]
[JsonSerializable(typeof(WodResponse))]
[JsonSerializable(typeof(IReadOnlyList<WodResponse>))]
[JsonSerializable(typeof(WodRankingResponse))]
[JsonSerializable(typeof(ChallengeRequest))]
[JsonSerializable(typeof(ChallengeResponse))]
[JsonSerializable(typeof(IReadOnlyList<ChallengeResponse>))]
[JsonSerializable(typeof(ChallengeRankingResponse))]
[JsonSerializable(typeof(ContestRequest))]
[JsonSerializable(typeof(GlobalEventsResponse))]
[JsonSerializable(typeof(GlobalWodRequest))]
[JsonSerializable(typeof(GlobalChallengeRequest))]
[JsonSerializable(typeof(BackupSettingsResponse))]
[JsonSerializable(typeof(PushDeviceRequest))]
[JsonSerializable(typeof(BackupSettingsRequest))]
[JsonSerializable(typeof(BackupRemoteResponse))]
[JsonSerializable(typeof(BackupReportRequest))]
[JsonSerializable(typeof(ContestResponse))]
[JsonSerializable(typeof(IReadOnlyList<ContestResponse>))]
[JsonSerializable(typeof(JoinContestRequest))]
[JsonSerializable(typeof(ContestRankingResponse))]
[JsonSerializable(typeof(UploadResultRequest))]
[JsonSerializable(typeof(ResultResponse))]
[JsonSerializable(typeof(ResultsPageResponse))]
[JsonSerializable(typeof(ResultsDetailPageResponse))]
[JsonSerializable(typeof(ShareResultRequest))]
[JsonSerializable(typeof(ReviewResultRequest))]
[JsonSerializable(typeof(HideResultRequest))]
[JsonSerializable(typeof(ArchiveResultRequest))]
[JsonSerializable(typeof(TransferResultRequest))]
[JsonSerializable(typeof(ResultVerdictRequest))]
[JsonSerializable(typeof(DeviceKeyRequest))]
[JsonSerializable(typeof(NoticesPageResponse))]
[JsonSerializable(typeof(ResetPasswordRequest))]
[JsonSerializable(typeof(PlatformAccountResponse))]
[JsonSerializable(typeof(PlatformActionRequest))]
[JsonSerializable(typeof(IReadOnlyList<PlatformBoxResponse>))]
[JsonSerializable(typeof(CreatePlatformBoxRequest))]
[JsonSerializable(typeof(CreatedPlatformBoxResponse))]
[JsonSerializable(typeof(AssignManagerRequest))]
[JsonSerializable(typeof(AssignedManagerResponse))]
[JsonSerializable(typeof(IReadOnlyList<PlatformAdminResponse>))]
[JsonSerializable(typeof(GrantPlatformAdminRequest))]
public sealed partial class ContractsJsonContext : JsonSerializerContext;

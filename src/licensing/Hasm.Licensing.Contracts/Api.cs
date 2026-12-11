using System.Text.Json.Serialization;

namespace Hasm.Licensing.Contracts;

// Wire DTOs of /v1 (architecture 6.6). The schema is PINNED by a contract test: no field beyond these is accepted, none can carry customer business data.
public sealed record ChallengeRequest(string InstallationId);
public sealed record ChallengeResponse(string ChallengeId, string Nonce, string ExpiresAt);
public sealed record InstallationInfo(string PublicKeySpki, string InstallationId, string KeyProtection, string Deployment);
public sealed record BuildInfo(string Version, int Major, string MajorGaDate);
public sealed record ActivationRequest(string RequestId, string ActivationCode, string ChallengeId, InstallationInfo Installation, string Product, BuildInfo Build, string Proof);
public sealed record ActivationResponse(string ActivationId, string LicenceId, string Entitlement, string? StatusToken, string ServerTime);
public sealed record RefreshRequest(string RequestId, string ChallengeId, int EntitlementSerial, BuildInfo Build, string Proof);
public sealed record StatusResponse(string StatusToken);
public sealed record ReleaseRequest(string RequestId, string ChallengeId, string CaseId, string Proof);
public sealed record ReleaseResponse(string ReleaseReceipt);
public sealed record KeyInfoDto(string KeyId, string State, string PublicKeySpki);
public sealed record KeysResponse(IReadOnlyList<KeyInfoDto> Keys);
public sealed record ErrorResponse(string Code);

/// <summary>Stable error codes of the service (architecture 6.6).</summary>
public static class ErrorCodes
{
    public const string ActivationCodeInvalid = "activation_code_invalid";
    public const string ActivationCodeRevoked = "activation_code_revoked";
    public const string ActivationLimitReached = "activation_limit_reached";
    public const string LicenceSuspended = "licence_suspended";
    public const string ProductMismatch = "product_mismatch";
    public const string VersionNotEntitled = "version_not_entitled";
    public const string DeploymentMismatch = "deployment_mismatch";
    public const string ChallengeInvalid = "challenge_invalid";
    public const string ProofInvalid = "proof_invalid";
    public const string RequestConflict = "request_conflict";
    public const string RateLimited = "rate_limited";
    public const string ActivationRevoked = "activation_revoked";
    public const string ActivationLost = "activation_lost";
    public const string TransferCaseRequired = "transfer_case_required";
    public const string InstallationMismatch = "installation_mismatch";
    public const string StatusNotApplicable = "status_not_applicable";
    public const string RequestInvalid = "request_invalid";
    public const string NotFound = "not_found";
    public const string LimitBelowActive = "limit_below_active";
    public const string TwoPersonRule = "two_person_rule";
    public const string InvalidState = "invalid_state";
    public const string DowngradeRefused = "downgrade_refused";
}

/// <summary>Canonical proof messages (architecture 6.1). The client signs <c>Canon.Message(SigningDomains.ActivationProof, canonical)</c> with the installation key.</summary>
public static class ProofMessages
{
    public static byte[] Activate(ActivationRequest r, string nonce) => Canon.Build(
        ("op", "activate"), ("requestId", r.RequestId), ("challengeId", r.ChallengeId), ("nonce", nonce), ("activationCode", r.ActivationCode),
        ("publicKeySpki", r.Installation.PublicKeySpki), ("installationId", r.Installation.InstallationId), ("keyProtection", r.Installation.KeyProtection),
        ("deployment", r.Installation.Deployment), ("product", r.Product), ("buildVersion", r.Build.Version), ("buildMajor", r.Build.Major.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ("buildMajorGaDate", r.Build.MajorGaDate));

    public static byte[] Refresh(string op, string activationId, RefreshRequest r, string nonce) => Canon.Build(
        ("op", op), ("activationId", activationId), ("requestId", r.RequestId), ("challengeId", r.ChallengeId), ("nonce", nonce),
        ("entitlementSerial", r.EntitlementSerial.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("buildVersion", r.Build.Version),
        ("buildMajor", r.Build.Major.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("buildMajorGaDate", r.Build.MajorGaDate));

    public static byte[] Release(string activationId, ReleaseRequest r, string nonce) => Canon.Build(
        ("op", "release"), ("activationId", activationId), ("requestId", r.RequestId), ("challengeId", r.ChallengeId), ("nonce", nonce), ("caseId", r.CaseId));
}

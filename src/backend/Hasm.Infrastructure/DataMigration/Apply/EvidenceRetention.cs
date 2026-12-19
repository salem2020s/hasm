using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Hasm.Infrastructure.Attachments;
using Hasm.Infrastructure.DataMigration.Analysis;

namespace Hasm.Infrastructure.DataMigration.Apply;

/// <summary>What the attachment contract returns for a stored original: the stored id, the encryption key id and the SHA-256 of the bytes that were stored.</summary>
public sealed record StoredOriginal(Guid AttachmentId, string? KeyId, bool Sensitive, string Sha256);

/// <summary>Port over the EXISTING attachment contract (a later adapter calls <c>AttachmentService.UploadAsync(..., sensitive: true)</c>, which encrypts with the existing company key management; no key is created or rotated here, nothing is deleted).
/// The attachment subject kind for migration stages must be registered by the attachment owner (shared registry, not edited here).</summary>
public interface IMigrationOriginalsStore
{
    Task<StoredOriginal?> StoreEncryptedAsync(Guid companyId, Guid stageId, Guid actor, string fileName, byte[] content, CancellationToken ct = default);
}

public sealed record MigrationEvidenceItem(string Template, string FileSha256, Guid AttachmentId, string KeyId);
/// <summary>The retained originals of one stage, bound to the analysis: every analysed file appears exactly once with its attachment id and key id. <c>ManifestHash</c> binds the stage, the analysis plan hash and every item.</summary>
public sealed record MigrationEvidenceManifest(Guid StageId, string AnalysisPlanHash, IReadOnlyList<MigrationEvidenceItem> Items, string ManifestHash);
public sealed record EvidenceRetentionResult(MigrationEvidenceManifest? Manifest, IReadOnlyList<MigrationIssue> Issues)
{
    public bool IsOk => Manifest is not null && Issues.Count == 0;
}

/// <summary>
/// DATA-14 (T-MIG-006): retention of the ORIGINAL uploaded files of a stage as encrypted, immutable evidence. Every file is hashed freshly and must equal an analysed file (<c>evidence_file_not_analysed</c>); everything is validated BEFORE the first byte
/// is stored. The store must answer sensitive, with a key id and with the same SHA-256 (<c>original_not_encrypted</c>, <c>original_store_mismatch</c>): otherwise the item is refused and the manifest is withheld (already stored originals are never deleted
/// here; the caller keeps the stage in Draft). The evidence of a stage is never removed by this code, the eligibility check delegates to the EXISTING <see cref="AttachmentRetentionEligibility"/> with an unknown legal boundary and the owner-pending
/// retention basis, so nothing is ever eligible while D-109/D-221 are open (<see cref="MigrationEvidenceRetention"/>).
/// </summary>
public sealed class MigrationOriginalsRetention(IMigrationOriginalsStore store)
{
    public async Task<EvidenceRetentionResult> RetainAsync(Guid companyId, Guid stageId, Guid actor, ControlAnalysisResult analysis, IReadOnlyList<(string Template, string FileName, byte[] Content)> originals, CancellationToken ct = default)
    {
        if (companyId == Guid.Empty || stageId == Guid.Empty || actor == Guid.Empty) return new(null, [new MigrationIssue("actor_invalid")]);
        if (!analysis.Passed || string.IsNullOrEmpty(analysis.PlanHash)) return new(null, [new MigrationIssue("analysis_not_passed")]);
        var issues = new List<MigrationIssue>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (template, _, content) in originals)
        {
            var sha = CanonicalMigrationReader.Sha256Hex(content);
            if (!analysis.Files.Any(f => f.Template == template && string.Equals(f.FileSha256, sha, StringComparison.Ordinal))) issues.Add(new MigrationIssue("evidence_file_not_analysed", Detail: template));
            else if (!seen.Add(template)) issues.Add(new MigrationIssue("duplicate_file_in_analysis", Detail: template));
        }
        foreach (var f in analysis.Files.Where(f => !seen.Contains(f.Template))) issues.Add(new MigrationIssue("evidence_original_missing", Detail: f.Template));
        if (issues.Count > 0) return new(null, issues);

        var items = new List<MigrationEvidenceItem>();
        foreach (var (template, fileName, content) in originals.OrderBy(o => o.Template, StringComparer.Ordinal))
        {
            var sha = CanonicalMigrationReader.Sha256Hex(content);
            var stored = await store.StoreEncryptedAsync(companyId, stageId, actor, fileName, content, ct);
            if (stored is null || stored.AttachmentId == Guid.Empty) { issues.Add(new MigrationIssue("original_not_stored", Detail: template)); break; }
            if (!stored.Sensitive || string.IsNullOrEmpty(stored.KeyId)) { issues.Add(new MigrationIssue("original_not_encrypted", Detail: template)); break; }
            if (!string.Equals(stored.Sha256, sha, StringComparison.Ordinal)) { issues.Add(new MigrationIssue("original_store_mismatch", Detail: template)); break; }
            items.Add(new MigrationEvidenceItem(template, sha, stored.AttachmentId, stored.KeyId!));
        }
        if (issues.Count > 0) return new(null, issues);
        return new(new MigrationEvidenceManifest(stageId, analysis.PlanHash!, items, ManifestHash(stageId, analysis.PlanHash!, items)), []);
    }

    /// <summary>True when the manifest still matches the analysis (same plan hash, exactly the analysed files) and its hash is intact.</summary>
    public static IReadOnlyList<MigrationIssue> Verify(MigrationEvidenceManifest m, ControlAnalysisResult analysis)
    {
        var issues = new List<MigrationIssue>();
        if (!string.Equals(m.AnalysisPlanHash, analysis.PlanHash, StringComparison.Ordinal)) issues.Add(new MigrationIssue("plan_changed_since_approval"));
        if (m.Items.Count != analysis.Files.Count || !analysis.Files.All(f => m.Items.Any(i => i.Template == f.Template && i.FileSha256 == f.FileSha256))) issues.Add(new MigrationIssue("evidence_changed_since_approval"));
        if (!string.Equals(m.ManifestHash, ManifestHash(m.StageId, m.AnalysisPlanHash, m.Items), StringComparison.Ordinal)) issues.Add(new MigrationIssue("evidence_manifest_tampered"));
        return issues;
    }

    private static string ManifestHash(Guid stageId, string planHash, IReadOnlyList<MigrationEvidenceItem> items)
    {
        var sb = new StringBuilder();
        void F(string v) => sb.Append(v.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(v).Append(';');
        F("hasm.migration.evidence-manifest.v1"); F(stageId.ToString("D")); F(planHash);
        foreach (var i in items.OrderBy(i => i.Template, StringComparer.Ordinal)) { F(i.Template); F(i.FileSha256); F(i.AttachmentId.ToString("D")); F(i.KeyId); }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }
}

/// <summary>Retention decision for migration evidence: ALWAYS preserve while the retention basis (D-109) is pending, the legal boundary (D-221) unknown, a legal hold applies, or the stage is not terminal. Reuses the existing attachment contracts; deletes nothing.</summary>
public static class MigrationEvidenceRetention
{
    public const string SubjectKind = "migration_stage";

    public static EligibilityResult Evaluate(Guid attachmentId, Guid stageId, string? keyId, bool removed, DateTimeOffset? removedAtUtc, IReadOnlyList<RetentionPolicyVersionView> policies, IReadOnlyList<LegalHoldView> holds,
        DateTimeOffset now, bool companyBusy = false)
    {
        var facts = new AttachmentRetentionFacts(attachmentId, SubjectKind, stageId, IsSensitive: true, IsRemoved: removed, RemovedAtUtc: removedAtUtc, KeyId: keyId, AlreadyPurged: false, Boundary: RelatedRecordBoundary.Unknown);
        return AttachmentRetentionEligibility.Evaluate(facts, policies, holds, new RetentionEnvironment(companyBusy, RetentionBasis.OwnerConfirmed), now);
    }
}

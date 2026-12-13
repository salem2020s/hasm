using SC = Hasm.Infrastructure.CompanyDatabase.CompanySchema.AttachmentScan;

namespace Hasm.Database.IntegrationTests;

/// <summary>
/// Owner decision A-1 Q3=B (2026-12-13): an attachment without scan evidence is never served, scanner on or off. Tests of OTHER features that download a stored file with scanning off give it genuine clean evidence first: a real
/// pending row moved to clean through the real transition (the database trigger validates it), only when the attachment has no scan row yet.
/// </summary>
internal static class ScanEvidenceSql
{
    public static string MarkClean(Guid attachmentId)
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        return $"DO $$ BEGIN IF NOT EXISTS (SELECT 1 FROM {SC.Table} WHERE {SC.AttachmentId} = '{attachmentId}') THEN " +
            $"INSERT INTO {SC.Table} ({SC.AttachmentId}, {SC.State}, {SC.CreatedBy}, {SC.CreatedAtUtc}, {SC.UpdatedBy}, {SC.UpdatedAtUtc}) VALUES ('{attachmentId}', 1, '{a}', now(), '{a}', now()); " +
            $"UPDATE {SC.Table} SET {SC.State} = 2, {SC.QuarantineState} = NULL, {SC.ScannerName} = 'clamd', {SC.ScannedAtUtc} = now(), {SC.Revision} = 2, {SC.UpdatedBy} = '{b}', {SC.UpdatedAtUtc} = now() WHERE {SC.AttachmentId} = '{attachmentId}'; " +
            "END IF; END $$";
    }
}

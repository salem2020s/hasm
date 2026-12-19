#!/usr/bin/env node
// Deterministic generator for COMPANY migration 0082, indexed audit evidence source (V-58 option (a), docs/evidence/sec-005/REQUESTS.md R-2, D-627, D-640).
// 0082 is the number allocated by D-668 (docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md). The draft had no generator (its index name was derived by hand); this one reproduces the same opaque name (seed hasm.company.audit-upload-evidence.v1: + token AuditUploadEvidence.IxSubject) on tools/schema/lib-b6-generator.cjs.
// The audit table and its columns are existing names resolved from CompanySchema.cs (BusinessAudit).
const { run } = require("./lib-b6-generator.cjs");
run({
  defaultNumber: "0082", slug: "audit_upload_evidence", csName: "AuditUploadEvidence", mapName: "AuditUploadEvidenceMap", seed: "hasm.company.audit-upload-evidence.v1:",
  title: "the indexed audit evidence source (V-58 option a)",
  template: (MIGRATION) => `-- Migration ${MIGRATION}: V-58 indexed evidence source, option (a) (docs/evidence/sec-005/REQUESTS.md R-2, docs/VERIFICATION-BACKLOG.md V-58, D-627; number allocated by D-668 in docs/strategy/mig/FINAL-NUMBERING-2026-12-15.md).
-- Forward-only and ADDITIVE: ONE partial index on the business-audit table (t_2db8cf1f, company migration 0002). No column, constraint, trigger, function, grant or row is added, changed or dropped; the append-only guards of the audit table are untouched.
-- Purpose: the attachment download gate finds the upload audit event (event type 1600) of one attachment by subject id; the table has no index on the subject, so every non-memoised lookup reads the whole company audit stream. The index covers exactly the 1600 rows.
-- Build note: a plain CREATE INDEX takes a SHARE lock on the audit table for the duration of the build (audit appends wait); CREATE INDEX CONCURRENTLY cannot run inside the migration transaction, so it is NOT used. Index name (opaque, D-029) derived by SHA-256 of the seed below plus the token.
CREATE INDEX {{AuditUploadEvidence.IxSubject}} ON [[BusinessAudit.Table]] ([[BusinessAudit.SubjectId]]) WHERE [[BusinessAudit.EventType]] = 1600;
`,
});

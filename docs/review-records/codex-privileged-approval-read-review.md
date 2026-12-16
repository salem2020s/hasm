# Independent review: origin/codex/privileged-approval-read-design @a7327a77 vs main 9c9b876d

Reviewer: independent Claude Opus agent; read-only (git diff/show/grep; no checkout, build, test, PG). One commit, 10 files, no protected-file/CI/backend/SQL change. Four role/membership approval-id inputs NOT authorized (screens absent; hold for 5.2 M-1..M-3 decision).

## Verdict: APPROVE (no Critical/High/Medium). Merge still needs green exact-head required checks on a7327a77 and the lead's ownership check.

## Conformance (docs/api-contracts/privileged-access-approval.md)
approvalRequestId optional, sent only when non-empty (MfaPolicy.tsx; api-client index.ts:1187); client checks GUID format only, server decides; existing approval_required/approval_unavailable texts shown AR/EN; id cleared on any payload change and kept for retry; never logged (trace off); input dir=ltr; shared ConfirmDialog/Field, no new styling.

## Findings
- Low: MfaPolicy.tsx uses type=password for the approval id (cannot visually check a GUID; browsers may offer to save). Prefer text + autoComplete=off.
- Low: e2e-016 spec:13-18 leaves company A policy at "all" if it fails midway; restore in teardown.
- Low/Info: evidence README links cheques-receivables-read.md at 1bb61b11 (only on batch/8-local, not main); resolves after Batch 8 merges. One README covers cheque/receivables/ageing.
- Info: toggle()/kind change also clear error; optional id field shown for all dialog opens; one unrelated URL assertion in e2e-005; errorCodes.test.ts perf refactor (assertions unchanged).

## Tests
mfaPolicy.test.tsx (ar/en sequence, PUT bodies, format gating, read-only hidden), Playwright AR/EN at 390/960 with axe and focus checks, e2e-016 real-backend flow, api-client step-up retry. None removed or weakened.

## NOT VERIFIED
Codex local results (3427 unit, 343 Playwright, 24 geometry, 10 real-backend); hosted checks at exact head; backend actually returns approval_required for all->off and harness broker accepts the policy payload (grep only); visual rendering/Tauri; Batch 8 contract not on main; mergeability.

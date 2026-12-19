# REQUEST (C17, TR-4.6-BUNDLE-AUDIT-APPROVAL): approval operation and audit event for the support bundle

Status: BLOCKED on two owner exact-hash items (a system migration and an audit event code). Nothing else of C17 is implemented; `support-bundle` stays classified `Ok` in `ApprovalRouting` and creates no database read and no audit event (the documented gap in `docs/PHASE-4.6.md`, tracker row TR-4.6-BUNDLE-AUDIT-APPROVAL). This is the single record of the request; do not re-ask.

## What is needed

1. **New `ApprovalOperation` value 9, `SupportBundle`** (`Hasm.Infrastructure/Approvals/ApprovalModel.cs`, persisted, never renumbered). Policy row (proposal, configurable defaults, same shape as `UpdateApply`): code `support.bundle`, `TargetIsUser` false, `EvidenceRequired` false, cooling-off zero, lifetime 72 h (shorter, for example 4 h, is acceptable: a bundle is created within the shift that asked for it), `Wired` true once its consumer exists.
2. **System migration** (exact SQL, owner exact-hash authorization, allocated in `docs/INTEGRATION-STATUS.md`): the CHECK `k_d9f9ca05` on the approval request table `t_90e09b4d` currently reads `c_1f31e6c7 BETWEEN 1 AND 8`; it must allow 1..9. The migration loader refuses DROP; the change is a `DROP CONSTRAINT` plus `ADD CONSTRAINT` of the same name with the wider range, therefore it needs the owner's exact-hash approval like every protected migration (the generator `tools/schema/system-approval.cjs` owns the opaque names and is protected). No other column, trigger or function changes (the state machine and the MAC are operation-agnostic).
3. **Audit event code(s)** for the bundle, allocated by the lead in the Phase 4.6 block of `docs/INTEGRATION-STATUS.md` (system stream; details carry the approval request id, the operator login, the destination label and the bundle section list, NEVER a path value, passphrase or content): `support.bundle.requested/created` (one code is enough: `created` with outcome in the detail) and `support.bundle.refused` (the existing refusal convention, cause code in the detail).

## Consumer (after the two items exist; about one small slice)

- `Hasm.Admin support-bundle` gains `--operator <administrator-login> --approval <request-id>`; the claim follows the `update-apply` pattern (`ApprovalServiceUpdateGate`-style gate, payload hash over the canonical command arguments: output directory label hash, encrypted flag, section list), consumed once, MFA proof of the named operator BEFORE anything is read (D-232 pattern).
- The classification moves from `Ok` to the approval-required class with the reason text of this request; `UpdateOutputPathCommandGate` and the support-bundle redaction regression (`OperationsRedactionRegressionTests`) are unchanged.
- C16 live inputs (`Diagnostics/SupportBundleLiveInputs.cs`, already built and unit tested) are wired in the same slice, because reading the system database (schema levels, journal state, company states) is exactly what the approval authorizes.
- Both pieces are inert behind the existing refusal while the approval operation is not `Wired`.

## Who reviews

- Migration SQL and the generator change: Cloud migration agent drafts, an independent Opus reviewer checks (protected, accounting-neutral, system database only), the owner approves the exact hash.
- Consumer and audit codes: independent Sonnet security review (new Admin command path, redaction), exact-head CI, no accounting content.
- Expected tests: operation 9 round trip in the approval service, claim refused without approval / wrong payload / second use, MFA refusal, audited refusal and creation, plus PostgreSQL class(es) for the widened CHECK (to be named by the migration agent for the registry).

## Not done and why

No migration, no enum value, no event code was created by this work (all three are owner/lead-reserved). The consumer was deliberately not built ahead of them: an approval-less database read in `support-bundle` would change its classification without the approval path (see PROGRESS.md C16).

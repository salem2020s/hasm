# Transition to Local-led development: Cloud transition report (2026-12-17)

Authority: owner directive "Final transition to Local-led development". No new tool, launcher, bridge or synchronization mechanism is introduced. Cloud: at most five agents including the lead; Local: at most four including its lead. Protected files, owner authorizations, accounting invariants, migration approvals, licensing gates (D-569), security requirements and the hosted CI deferral are unchanged. No branch deletion is authorized.

## Operating model from now on
- **Local owns** product development, implementation planning, work allocation, wiring, implementation corrections, repository hygiene and historical recovery, and the Rolling Work Queue (`docs/COORDINATION.md` (r) and the STATUS files). Cloud no longer supplies assignments and does not edit Local's planning records.
- **Cloud owns** UI/UX design and design-fidelity review (temporary, Codex unavailable), independent QA, accounting/security reviews, independent PostgreSQL and full-stack validation, integration of approved deliveries (including ordinary merges and documentation-only conflict resolutions), tree verification (integrated means the code and its committed tests are in the remote file tree), progress/readiness audit, release assessment and owner-decision consolidation. Review findings reach Local through review records in `docs/review-records/`. Cloud does not implement product code from now on.

## 1. Cloud programming work: completed or preserved (exact refs)
Integration branch `feature/batch-1-2-cloud` @ `bd98bbe5830f` (remote verified). All branches below are preserved (none deleted); merged ones are ancestors of the head unless stated.

| Work | Branch @ head | State |
|---|---|---|
| Q-C9 CLOUD-OPS-1 recovery (installer/update C08 C09 C14 C17 C22 C25, WIN-007 F2/F3) | `claude/recover-cloud-ops-1` @ d522b8d54de8 | integrated, Opus APPROVE |
| Q-C2 MASTER-04 wiring (non-shell) | `claude/q-c2-wiring` @ f75d44858eae | integrated; `messages.test` 19-key failure still open (Local texts, see Q-L14) |
| Q-C14 Q-L5 offline drafts + corrections M-1..M-4 | `claude/q-c14-l5-fixes` @ 13a9abcf4a01 | INTEGRATED by merge f86afcbbab2c (the earlier record was wrong; code was absent until then; tree verified) |
| Q-C15 Q-L7 corrections | `claude/q-c15-l7-fixes` @ 4612437b47b8 | integrated |
| Q-C16 E2E-LWV3 spec fixes | `claude/q-c16-e2e-fixes` @ 3c987b9e4e5a | integrated; 56/56 real-backend E2E (local evidence) |
| Q-C10 N-6 guard tests rounds 6-15 | `claude/q-c10-n6-guards` @ 4c4fa4773a68 | integrated; 70/70 guard classes |
| Q-C11 test warning triage | `claude/q-c11-warn-and-allowlist` @ f336b3c3f81d | integrated; Hasm.Infrastructure.Tests 8345/8345 on the merged tree (the one-line warning fix in `EngineCallerEnumerationTests.cs` not applied: file carries the Q-C10 rounds) |
| Q-C17 GRNI receipt-line predicate (0067 rule) | `claude/q-c17-grni-predicate` @ 57445ed4cd14 + `claude/q-c17-fix` @ 2fe3a86d153c | integrated; Opus review requested changes, M-1 fixed (S09), registry raised; PG facts S07-S09 await `pg-full11` |
| Q-L2 corrections M-1..M-3 | `claude/q-l2-intake` @ 5207756e427b (merged Local head d5445c754100) | integrated, Opus APPROVE; PG facts await `pg-full11` |
| Reviews: Q-L1, Q-L3, Q-L5, Q-L6, Q-L7, Q-L8, Q-L2, Q-L4, Q-L10, Q-L11, Q-L12, Q-C17 | records in `docs/review-records/` (review branches `claude/ql8-review` 73a25a543314, `claude/qc17-review` e2327cee7934, `claude/ql2-review` e016fb94cb9e, `claude/ql4-review` 1421ff0fc9cc, `claude/ql10-review` 3a68cca74efc, `claude/ql11-review` 01c7fda7e768, `claude/ql12-review` c8ce8b64dc4c) | record files copied to the integration branch |

Local deliveries (heads reviewed): Q-L2 d5445c754100, Q-L8 e740b4de95eb, Q-L10 f9f419d6e86d, Q-L11 6c1f66debb77 (integrated with `retryRun` removed, 21 to 20 tests), Q-L12 b971b881c60d, Q-L4 a8d05e0ebe89 (evidence only, NOT merged: the author's Windows/WSL user name appears in 9 files of a public repo), Q-L5 6900fdb5d57c.

## 2. Released implementation areas (Cloud holds no implementation reservation; no Cloud implementation agent is running)
Local may start any of these now. Cloud will only review and integrate:
1. **Q-L13** Rust draft-store hardening (`draft_store.rs`: hash over-long scope names, directory fsync, purge policy for done drafts). 
2. **Q-L14** lwb1 catalogue wording correction (then the two `Object.assign` lines in `messages.ts`, which is a Cloud-owned shared file today: Local may now make that one-line registration; Codex-owned UI files stay untouched).
3. **Q-L15** report-discovery real-backend E2E.
4. **Wiring** of integrated Local deliveries: Q-L10 `TauriDraftStore` Rust commands (`draft_store_put/get/list/delete/wipe/wipe_others` are NOT registered in the Rust `invoke_handler`; Cloud request Q-L10-1; Tauri crate build NOT VERIFIED here), Q-L11 adapters behind the authenticated client, Q-L2 requeue route and tick driver wiring (retry ROUTE stays 501).
5. **Q-L8 follow-ups** (Lows L1-L5: untested guard branches, StopService wait, delete semantics) and the Q-C5 reconciliation of the branch executors versus C22/C25 (decision H2) in `claude/lw-m12-installer` @ 2521a5fe993d (REQUEST-CHANGES record `q-c5-installer-review-2026-12-17`; the branch is NOT integrated and carries the exemption patch question).
6. **Open Lows** recorded in `docs/evidence/queue/Q-C14-NOTES.md` (Q-L5, Q-L10, Q-L12 follow-ups: `cli-reference.md` exit-code corrections, backoff-cap test, recurring Lows R-2..R-6).
7. **Historical recovery** per `docs/evidence/repo-hygiene/HYG7-HANDOVER-TO-LOCAL.md` (RP items), including RP-05 V-20 TOTP flake (`claude/v20-fix2` @ 50660175c4fb), RP-04a/b, RP-06, RP-07.
Local selects further approved work from `docs/ROADMAP.md` and the SRS; Cloud audits claims independently.

## 3. Areas still reserved or in use by Cloud
- None reserved for implementation. **In progress (validation only, Cloud):** `pg-full11` full PostgreSQL suite on `bd98bbe5830f` (local evidence); result will be recorded in `docs/COORDINATION.md` by Cloud. Local must not start PostgreSQL clusters on the Cloud VM and uses its own sanctioned entry on its machine.
- Reserved by design (unchanged): protected files (`CLAUDE.md`, `docs/CLAUDE-OPERATIONS-REFERENCE.md`, `docs/SESSION-ROTATION.md`, `.github/**`, `tools/verify/**`, `tools/schema/**`, `tools/roadmap/**`, policy JSON, any Migrations directory, `PermissionCatalog`/`PrivilegedAccess`/presets, pinned licensing scan tests); Codex-owned UI files stay design-controlled (App.tsx, AppShell, WorkspaceFrame, Tabs, app.css, packages/ui, components.tsx, commands/, screenRegistry.tsx) until Cloud issues a design clearance.

## 4. Repository hygiene
Full handover: `docs/evidence/repo-hygiene/HYG7-HANDOVER-TO-LOCAL.md`.

## 5. Outstanding designs (Cloud, UI/UX)
Design clearance still owed for the blocked screens (Q-C7): Screen B, allocation host, report designers and print preview, purchasing/sales screens, FX, cheque and inter-branch screens, and the N-2/N-3 decisions (DS-05 template link; original reference on a 409). Cloud will inspect the approved Codex references first (`docs/UI-UX-DESIGN-SPECIFICATION-v1.0.md`, Revision 3/4/5 packages, `docs/DESIGN-FIDELITY-DOD.md`) and publish clearances in `docs/evidence/design/` per screen, partially implemented screens first, no redesign. Not yet started.

## 6. Outstanding independent reviews and validation
- `pg-full11` (full PostgreSQL suite, exact head) running.
- Opus accounting review of `CostOfSalesDerivation.cs` (slice D) before any wiring; GRNI/landed cost, FX, cash/cheque posting, credit-limit wiring, DrTokenVerifier, data-migration wiring remain Opus-review items when Local delivers them.
- Independent review of everything Local delivers next (Q-L13..Q-L15 and wiring).
- Native Windows/Tauri validation of the final combined candidate (Q-C9 + Q-L5/Q-C14 + Q-L10): NOT VERIFIED; needs the owner-side `cargo fetch --locked` / `npm ci` and SHA-pinned commands.
- Hosted CI: none for the batch (deferral unchanged).

## 7. Blockers requiring the owner
1. HYG6 deletion requests A/B/C (not authorized; deletion is owner-side because the agent proxy refuses ref deletion).
2. Owner-side `cargo fetch --locked` and `npm ci` on Windows for the Q-L4 candidate validation.
3. Q-C6: harness allowlist entry `company.printtemplates.design` is a write permission; the allowlist test and header forbid it; needs an owner decision (affects only a Local E2E).
4. R3/R4 reports: nobody can hold `company.sales.view` or `company.purchasing.view` (no preset, API refuses, harness allowlist has none): allowlist additions or a preset role decision to exercise the authorized paths end to end.
5. Protected authorizations (Q-C4 package: roadmap generator exact bytes, CI/guard diffs, `claude/mig-guard-harden` migrations, chain tails 0083..0086 / 0049..0054, D-214 gates, D-569, preset matrix), vite lockfile PR to `main` (`claude/vite-lockfile-bump` @ e29242ca3ac4), exemption patch recommendation NO (rename instead).
6. N-2/N-3 design decisions (Cloud can clear them if the owner confirms Cloud may decide within the approved designs).

## 8. What Local can safely start now
Everything in section 2. Rules: one writer per branch/worktree; never touch protected files or Codex-owned UI files without a design clearance; migrations are written as requests (Cloud drafts, owner authorizes by exact hash); PostgreSQL only through the sanctioned entries; claim files in the STATUS record; every delivery must have all implementation and test files committed on the exact remote head (reviewers check with `git ls-tree` on a clean checkout).

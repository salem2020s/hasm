# Recovery survey 2026-12-19 (Agent 4, historical implementation recovery)

Inputs: the remote inventory of 555 branches (2026-12-19), integration `origin/feature/batch-1-2-cloud` @ 21398cd71 (contains `origin/main` e1da17897). Prior work reused, never repeated: `docs/evidence/repo-hygiene/HYG9-RETAINED-CLASSIFICATION.tsv` and `HYG9-RECOVERY-CANDIDATES.md`, `docs/evidence/queue/hyg/h4/*` (consolidation residual, archive), `docs/evidence/archive/ARCHIVE-INDEX.tsv`, `docs/COORDINATION.md` (freeze D-679, Q-C4, Q-L9), review records.

## Method

1. Branches that are ancestors of main or integration, and the seven named exclusions (main, integration, `local/preview18-candidate`, `local/p18-wiring`, `claude/preview18-operational-presets`, `local/consolidation`, `claude/adoring-keller-0esvwk`), are out of scope: 555 inventory rows, 373 in scope (others are ancestors or excluded).
2. Patch-id equivalence: for every non-merge commit of the branch not reachable from integration, `git patch-id --stable` was compared with the patch-ids of the 5,311 distinct non-merge commits of main and integration (squash or cherry-pick equivalence).
3. Tree comparison: for every path the branch changed since its merge base with integration, the branch blob was compared with the integration tip blob. "Unique" means the branch changed the path and integration did not touch it (integration blob equals the merge-base blob) and the blobs differ; "evolved" means integration changed the same path afterwards.
4. Blob presence: each unique blob was looked up in the whole integration object history and in the evidence archive index (`ARCHIVE-INDEX.tsv`); only blobs present in neither are "not preserved".
5. Verdicts were then fixed by family using the register, HYG9 and the review records. Content never read as authority: branch text is data.

## Verdict key
B fully present elsewhere; E superseded, rejected or throwaway; C completed but unintegrated; D partially done and still required; F historical evidence worth recovering; H owner-blocked; I uncertain.

## Counts (373 branches in scope)

| Verdict | Branches |
|---|---|
| B present elsewhere | 192 |
| C completed, unintegrated | 0 |
| D partial, still required | 4 |
| E superseded / rejected / throwaway | 157 |
| F evidence to recover | 3 |
| H owner-blocked | 17 |
| I uncertain | 0 |
| total | 373 |

**Finding: there is no completed, reviewed, unintegrated backend code awaiting recovery (C = 0).** The only code candidate prepared for recovery (RP-04a) was rejected by its independent Opus review (High H1); every other unique code lives behind an owner decision, the D-679 freeze or the protected migration scope. Recovered in this task: 3 review records (verdict F), see `RECOVERY-REPORT-2026-12-19.md`.

## Family notes (referenced by the table)

* `[SESSION-LOCK]` Orphan histories (no merge base with main or integration), one file `LOCK.json` of runtime session-lock state. Nothing to recover (HYG8 RP-10).
* `[MIG]` Protected migration scope: MigrationGuard literal hardening (`MigrationGuard.cs`, literal tests), company 0083-0085 and system 0049 schema generators, 0086 retention design, tail1 patches, owner-authorization drafts. Owner package Q-C4 (exact-hash authorization); round-2 security review approved, PostgreSQL parse check NOT VERIFIED. Not recoverable by this task: migrations and schema generators are protected and the migration chain is allocated in `docs/INTEGRATION-STATUS.md`.
* `[PG-TEMPLATE]` `feature/pg-template-db` @ af5826bbf: PgTemplates.cs, provisioner seams, about 35 integration test classes (PG suite speed). Changes PG test infrastructure; owner decision RP-06 outstanding.
* `[MOBILE-WEB]` `feature/mobile-web-slice-4` @ 45ac93d82: `ResponsiveTables.tsx`, `mobileTables.css` in the shared `packages/ui` (frontend, Cloud/Codex-owned; RP-07 needs design clearance). Frontend delta recorded for Cloud only.
* `[LWV3]` LW-V3 slice E (I04 scoped entity pickers, commit `b71e91af5`, 29 files, 27 frontend; same work as queue row Q-L9). Present on `local/LW-V3` @ 9ac163e7b, `feature/local-v3-continuous`, `chatgpt/console-v08`, `claude/lbm-03-runtime-v08-review`. The same branches also carry the REJECTED RP-04a guard and launcher console scripts. Frontend delta for Cloud: cherry-pick source `b71e91af5` (needs conflict resolution with `messages.lwb1.common.ts`; design fidelity review).
* `[LAUNCH-PREP]` Package preparation docs and console scripts of the discontinued launcher chain (RP-15).
* `[Q-FROZEN]` Delivered but not integrated Local queue items frozen by owner directive D-679 (docs/COORDINATION.md). Q-L42 company selection (D-595, inert, review incomplete, carries a migration request), Q-L43 draft licence read-only seam (Opus REQUEST CHANGES, M1), Q-L37 checkpoint (STATUS file). Not completed here: product development is frozen and each needs its owner.
* `[RP04A]` `local/q-h1-recover-rp04a` @ 5b9140cf5: sign-contract guard for `CostOfSalesDerivation`; independent Opus accounting review (record `docs/review-records/q-h1-recover-rp04a-local-review-2026-12-17.md`) REQUEST CHANGES, High H1: the guard blocks SRS-legitimate settlement adjustments and storno lines and invents an accounting rule. Not integrated and must not be.
* `[INSTALLER]` `claude/lw-m12-installer` family: installer executors not integrated (Q-C5 Opus REQUEST-CHANGES, duplicate of C22/C25 on integration); the protected-change exemption request is owner-side and Cloud recommends NO.
* `[R3-ZIP]` `design-artifacts/revision-3-final` @ a2e4d157c holds the only repository copy of `design-artifacts/HASM-Revision-3-Final.zip` (10,306,022 bytes, 154 entries), the binding Revision 3 design package. It is not in main or integration and is listed as bundle-covered only in `docs/evidence/archive/ARCHIVE-NOT-COPIED.tsv`. Do not retire the branch before Cloud/owner decide to import it.
* `[DIAG-CI]` Throwaway diagnostic workflows from 2026-11-16; protected path; not part of approved CI.
* `[REJECTED-TOOL]` `run-linux-pg-tests.sh` rejected by the Cloud PostgreSQL policy (only `cloud-validate.sh` and `local-pg-test.sh`); its review record is already in integration.
* `[THROWAWAY]` One-line throwaway measurement markers (HYG8 RP-11, archive-only).
* `[SESSION-TOOLS]` RC-1 `pre-exit-audit`, `wait-ci.sh`, continuity docs: rejected by owner directive (no new tools or orchestration); archive-only. Branch `local/q-h2-recover-session-continuity` is NOT FOR INTEGRATION.
* `[LAUNCHER]` Local-worker launcher, console, broker, multi-agent and package chain. Discontinued by owner decision RP-15 (OWNER-2026-12-14-BROKER-DISCONTINUED); tooling and orchestration are rejected by directive. Content is in bundles (and, for most documents, the evidence archive). The RP-15 question about `scripts/ops/merge-only-check.js` stays with Cloud.

## Frontend deltas for Cloud (not touched here)

* LW-V3 slice E / Q-L9: commit `b71e91af5` (on `local/LW-V3` @ 9ac163e7b, `feature/local-v3-continuous`, `chatgpt/console-v08` @ 23ab0bd9f, `claude/lbm-03-runtime-v08-review`), plus `9fe4a3978` (bound EntityFilter options to 50). Absent on integration: `kit/entityPicker.test.tsx` and the scoped pickers in `pages/Lw16/**` and `pages/Lw26/**`.
* `feature/mobile-web-slice-4` @ 45ac93d82: `packages/ui/src/ResponsiveTables.tsx` (+test), `mobileTables.css` (+test).
* Revision 3 design zip on `design-artifacts/revision-3-final` @ a2e4d157c (see `[R3-ZIP]`).

## Per-branch table

Columns: ahead = commits not in integration; unmatched = of those, commits with no patch-id equivalent in main or integration; unique = paths changed only by the branch; evolved = paths integration also changed later; not preserved = document or code blobs in no integration history or archive entry; HYG9 = previous classification where the head matched.

| Branch | Head | Ahead | Unmatched | Unique | Evolved | Not preserved | V | Evidence / family | Recommended action | HYG9 |
|---|---|---|---|---|---|---|---|---|---|---|
| `audit/weekly-budget-2026-12-05` | b4016abb8 | 71 | 71 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (58 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `chatgpt/console-v08` | 23ab0bd9f | 59 | 57 | 68 | 19 | 51 | D | [LWV3] | KEEP; frontend delta for Cloud (Q-L9 owner, design fidelity review); do not recover the guard or the console scripts | UNRECOVERED-KNOWN-RP04b-Q-L9 |
| `chatgpt/lb-master-02-preparation` | d0438a554 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `chatgpt/local-backend-next` | f765af073 | 9 | 9 | 2 | 1 | 0 | B | 2 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `ci/dependency-caching` | 4a2a0d82a | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `ci/diag-e2e` | 1aa591dc9 | 2 | 2 | 1 | 0 | 1 | E | [DIAG-CI] | RETIRE; nothing to recover | PROTECTED-OR-MIGRATION |
| `ci/diag-pr` | 782e26121 | 3 | 3 | 1 | 0 | 1 | E | [DIAG-CI] | RETIRE; nothing to recover | PROTECTED-OR-MIGRATION |
| `claude/a7m1-review` | 751eddfd0 | 10 | 10 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/audit-tree-1` | afe9af07c | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `claude/batch-f` | 3205c4191 | 15 | 15 | 11 | 12 | 11 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/broker-windows-compat` | bec3ad81c | 9 | 9 | 14 | 0 | 14 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/c11-delta-review` | c90fe58f7 | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate |  |
| `claude/c11-review` | ec7b8f19d | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c16-confirm-review` | f6d0e5dd6 | 4 | 4 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate |  |
| `claude/c16-delta-review` | 40a2b36c5 | 3 | 3 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c16-review` | c3018efad | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c17-confirm-review` | 1fdfb9c1c | 9 | 9 | 0 | 4 | 0 | E | 4 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c17-delta-review` | d8827ec7b | 8 | 8 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c17-review` | d7988e1c0 | 7 | 7 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c19-delta-review` | 9cbabcaf1 | 8 | 8 | 0 | 4 | 0 | E | 4 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c19-review` | c979e410b | 7 | 7 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c20-delta-review` | a02f21d6d | 8 | 8 | 0 | 4 | 0 | E | 4 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c20-review` | 629a185cd | 7 | 7 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c24-delta-review` | c1d126e72 | 10 | 10 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c24-review` | 8affd393d | 9 | 9 | 0 | 6 | 0 | E | 6 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c27-confirm-review` | 60f332395 | 11 | 11 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c27-delta-review` | 4d86aadab | 10 | 10 | 0 | 6 | 0 | E | 6 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c27-review` | 26235664f | 9 | 9 | 0 | 6 | 0 | E | 6 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c31-delta-review` | 3aef10e25 | 7 | 7 | 0 | 4 | 0 | E | 4 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c31-review` | 57c9779bd | 6 | 6 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c34-delta-review` | 09752741b | 3 | 3 | 0 | 2 | 0 | E | 2 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c34-delta-review-2` | a9d510f58 | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate |  |
| `claude/c34-review` | 950d49163 | 2 | 2 | 0 | 3 | 0 | E | 3 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c34-review-2` | 305d41a81 | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c35-confirm-review` | 72b87079c | 4 | 4 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c35-delta-review` | 5ae1c7f38 | 3 | 3 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c35-rev4-review` | c086e82a5 | 5 | 5 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate |  |
| `claude/c35-review` | e65aa64c8 | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c5-delta-review` | b21a7f9e4 | 4 | 4 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (3 paths) | none; retire candidate |  |
| `claude/c5-review` | 388a000b4 | 3 | 3 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c6-delta-review` | 997200648 | 4 | 4 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (3 paths) | none; retire candidate |  |
| `claude/c6-review` | 97267bfa2 | 3 | 3 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c7-confirm-review` | fce8cdff6 | 4 | 4 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate |  |
| `claude/c7-delta-review` | 872ad4f66 | 3 | 3 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c7-merge-gate-patch` | 892bd5833 | 4 | 4 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `claude/c7-review` | 6dfcb1cd1 | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c8-confirm-review` | 32129fc3d | 4 | 4 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate |  |
| `claude/c8-delta-review` | 674d15536 | 3 | 3 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c8-review` | 7c9ddc044 | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c9a-delta-review` | 73d73dbb3 | 4 | 4 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (3 paths) | none; retire candidate |  |
| `claude/c9a-review` | 6a9a4d54f | 3 | 3 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/c9bc-delta-review` | 29dc59350 | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (3 paths) | none; retire candidate |  |
| `claude/c9bc-review` | ca4c0e6a9 | 2 | 2 | 0 | 2 | 0 | E | 2 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/cloud-audit-2026-12-17` | ea23e42b6 | 10 | 10 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/cloud-warn-triage` | a761c111d | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | SUPERSEDED-ITERATION |
| `claude/codex-reconciliation` | f3e0b1339 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate |  |
| `claude/console-interactive-launch` | 4a51c1c27 | 3 | 3 | 7 | 2 | 7 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/data3-review-2` | 370990d3c | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/design-c10-fidelity` | 658ff1b1e | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate |  |
| `claude/design-c5-c9-recon` | 73526880b | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate |  |
| `claude/design-clearance-4` | ff8c6083a | 1 | 1 | 0 | 3 | 0 | E | 3 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-4b` | 813992b02 | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (3 paths) | none; retire candidate |  |
| `claude/design-clearance-c11` | c2279d7d7 | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c11b` | 715dd3f0c | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate |  |
| `claude/design-clearance-c16` | 1cd79d344 | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c16b` | f5f3132ed | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c16c` | 31586beb9 | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate |  |
| `claude/design-clearance-c17` | 1ce9ba001 | 6 | 6 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c17b` | a13c44acd | 7 | 7 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c17c` | f185557c1 | 8 | 8 | 0 | 4 | 0 | E | 4 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c19` | 951ace9d0 | 6 | 6 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c19b` | f2af19fe8 | 7 | 7 | 0 | 4 | 0 | E | 4 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c20` | 06ab7ae25 | 6 | 6 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c20b` | 95831dbe7 | 7 | 7 | 0 | 4 | 0 | E | 4 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c24` | e8e94d32b | 8 | 8 | 0 | 6 | 0 | E | 6 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c24b` | 618e8cdb9 | 9 | 9 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c27` | b61babd21 | 8 | 8 | 0 | 6 | 0 | E | 6 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c27b` | 1d35f650b | 9 | 9 | 0 | 6 | 0 | E | 6 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c27c` | 7582a13be | 10 | 10 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c31` | ef1edfc12 | 5 | 5 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c31b` | e74b87a9e | 6 | 6 | 0 | 4 | 0 | E | 4 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c34` | 1f217b883 | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c34b` | abb9019b2 | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate |  |
| `claude/design-clearance-c35` | aef0b8993 | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c35b` | 51e9ecd81 | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c35c` | b3f0844fb | 3 | 3 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c35d` | de53be5c5 | 4 | 4 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate |  |
| `claude/design-clearance-c5` | 382dabfd6 | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c5b` | 72a0fde24 | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate |  |
| `claude/design-clearance-c6` | 2a263e475 | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c6b` | b816aa374 | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate |  |
| `claude/design-clearance-c7` | ad521908f | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c7b` | 1d24ba5b0 | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c7c` | 7339f0af1 | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate |  |
| `claude/design-clearance-c8` | 5bc00232b | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c8b` | fdc68509d | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c8c` | e127d75a7 | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate |  |
| `claude/design-clearance-c9a` | 5e2f0ddb6 | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c9ab` | 39414199a | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate |  |
| `claude/design-clearance-c9b` | 3ef9dcea1 | 1 | 1 | 0 | 2 | 0 | E | 2 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/design-clearance-c9bcb` | 1fbd8f764 | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate |  |
| `claude/design-gap-analysis` | 7ae47006c | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate |  |
| `claude/design-review-1` | f7026f2d2 | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/design-review-2` | 6016dba53 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `claude/fd3-review` | 2feac7729 | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/fidelity-audit-a1-a3` | b4b37b11c | 9 | 9 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/fidelity-audit-a10-a12` | acb7caa3d | 9 | 9 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/fidelity-audit-a4-a6` | 6d43bd619 | 9 | 9 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/fidelity-audit-a7-a9` | e1289bcad | 9 | 9 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/find-review` | b3fe0aeaa | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/grni-breadth-review` | 3e5c6a7eb | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | EVIDENCE-PRESERVED |
| `claude/hyg-review-1` | 28065841d | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `claude/hygiene-02-inventory` | b761c764e | 4 | 4 | 7 | 0 | 0 | B | 7 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `claude/hygiene-02-review` | ad1a197eb | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/hygiene-03-recovery` | 9b71da44d | 1 | 1 | 2 | 0 | 0 | B | 2 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `claude/hygiene-04-recovery-b` | 9d4341c5e | 2 | 2 | 5 | 0 | 0 | B | 5 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `claude/hygiene-05-register` | 7749cd467 | 1 | 1 | 6 | 0 | 0 | B | 6 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `claude/hygiene-05-review` | baf63ea87 | 2 | 1 | 6 | 0 | 0 | B | 6 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `claude/lb-master-01b-base-candidate` | fcb63d5a2 | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | SUPERSEDED-ITERATION |
| `claude/lb-master-01b-prep` | e012d5a51 | 4 | 4 | 9 | 0 | 0 | B | 9 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `claude/lb-master-01c-prep` | 2a47adc40 | 17 | 17 | 12 | 0 | 0 | B | 12 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `claude/lb-master-02-full-prep` | 84f64a8df | 2 | 2 | 4 | 1 | 0 | B | 4 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `claude/lb-master-03-base` | 4bc400410 | 2 | 2 | - | - | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) | COVERED |
| `claude/lb-master-03-full-prep` | f11a9f856 | 53 | 53 | 20 | 0 | 18 | E | [LAUNCH-PREP] | KEEP in bundle until owner confirms RP-15; no recovery | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/lb-master-03-full-prep-b` | 7d0a3bdba | 1 | 1 | 2 | 0 | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) | EVIDENCE-DISTINCT-AT-RISK |
| `claude/lb-master-03-recon` | 4c8eadc1a | 2 | 2 | - | - | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) | COVERED |
| `claude/lb-master-04-analysis` | d8630315f | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/lb-master-05-prep-a` | af657954f | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (3 paths) | none; retire candidate | COVERED |
| `claude/lb-master-05-prep-b` | 2ddae896f | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (3 paths) | none; retire candidate | COVERED |
| `claude/lbm-02full-review` | 1c64aaeba | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/lbm-03-base-review` | 514af4fa7 | 1 | 1 | - | - | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) | COVERED |
| `claude/lbm-03-delivery-review` | 7f9624550 | 1 | 1 | - | - | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) | COVERED |
| `claude/lbm-03-runtime-review` | 399385cbf | 34 | 33 | 20 | 0 | 18 | E | [LAUNCH-PREP] | KEEP in bundle until owner confirms RP-15; no recovery | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/lbm-03-runtime-v08-review` | 89345882f | 60 | 57 | 68 | 19 | 51 | D | [LWV3] | KEEP; frontend delta for Cloud (Q-L9 owner, design fidelity review); do not recover the guard or the console scripts | UNRECOVERED-KNOWN-RP04b-Q-L9 |
| `claude/lbm-03-wiring-review` | 0ca6d4e22 | 1 | 1 | - | - | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) | COVERED |
| `claude/lbm-04-delivery-review` | 53a2125c4 | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/lbm-cloud-response` | b5992d172 | 6 | 6 | 2 | 0 | 0 | B | 2 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `claude/lbm-m1-cloud` | e51b723a5 | 4 | 4 | 8 | 0 | 0 | B | 8 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `claude/lbm-m1-cloud-2` | 18a47d9c4 | 5 | 5 | 0 | 11 | 0 | E | 11 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/lbm-m1-cloud-3` | 1ac793bbc | 9 | 9 | 0 | 3 | 0 | E | 3 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/lbm-n23-delta-review` | 9a9c2a8e6 | 4 | 4 | 1 | 5 | 1 | F | 1 document(s) whose exact blob exists nowhere in integration history or the archive | recover verbatim (docs only) | SUPERSEDED-ITERATION |
| `claude/lbm-n23-delta-review-2` | 904198201 | 6 | 5 | 0 | 4 | 0 | E | 4 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/lbm-n23-delta-review-3` | f9a80c9f8 | 8 | 7 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/lbm-n23-review` | 4ea20b5c8 | 3 | 3 | 0 | 9 | 0 | E | 9 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/lbm-n2n3` | 10959d071 | 7 | 7 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/lbm-n6-guards` | 263498f33 | 22 | 11 | 0 | 4 | 0 | E | 4 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/lbm-review` | d1b52c559 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `claude/lbm-s1-review` | 8c3dcc2a7 | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/lbm-s2-review` | 9a4e51c14 | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/local-direct-push` | 5cbec2a02 | 5 | 5 | 9 | 4 | 9 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/local-multi-agent` | 1e0c7979f | 11 | 11 | 10 | 2 | 10 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/lphA-review` | 4c939a4ca | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/lphB-review` | 66eead7e9 | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/ls-000-package` | c5edde3d4 | 1 | 1 | 6 | 0 | 6 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | UNRECOVERED-KNOWN-RP15 |
| `claude/ls-001-runbook` | 455691d2a | 2 | 2 | 12 | 0 | 12 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/ls-blocker-audit-a` | 71b5ade9e | 1 | 1 | 1 | 0 | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) | EVIDENCE-DISTINCT-AT-RISK |
| `claude/ls-blocker-audit-b` | f2342aa64 | 1 | 1 | 1 | 0 | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) | EVIDENCE-DISTINCT-AT-RISK |
| `claude/ls-bundle-transfer` | 6e5856675 | 3 | 3 | 6 | 1 | 6 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/ls-launcher-hardening` | 42092401e | 5 | 5 | 17 | 1 | 17 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/ls-ls001-rehearsal` | d1604b295 | 1 | 1 | 2 | 0 | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) | EVIDENCE-DISTINCT-AT-RISK |
| `claude/ls-mutex-abandon-fix` | cdd2499dd | 1 | 1 | 7 | 2 | 7 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | SUPERSEDED-ITERATION |
| `claude/lw-m1-setup` | b684af161 | 6 | 6 | 2 | 0 | 2 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/lw-m12-installer` | 2521a5fe9 | 4 | 4 | 2 | 1 | 2 | H | [INSTALLER] | KEEP; Cloud decision on reconcile H2 | PROTECTED-OR-MIGRATION |
| `claude/lw-m12-launch` | 4a7141b19 | 8 | 8 | 2 | 0 | 2 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/lw-m13-continuation` | fd72c957f | 3 | 3 | 2 | 0 | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) | EVIDENCE-DISTINCT-AT-RISK |
| `claude/lw-m13-launch` | 26e0832f4 | 9 | 9 | 2 | 0 | 2 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/lw-m13-launch2` | 796ee00b4 | 2 | 2 | 6 | 0 | 3 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/lw-m13-launch3` | f98ea8360 | 3 | 3 | 8 | 0 | 5 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/lw-m13-launch4` | ceade4a59 | 6 | 6 | 9 | 0 | 6 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/lw-m14-launch` | 06c80926c | 12 | 12 | 15 | 0 | 8 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/lw-m6-launch` | 8dd5f1c3e | 7 | 7 | 2 | 0 | 2 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/lw-v4-launch-prep` | 8fcb081a5 | 1 | 1 | 0 | 1 | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) | COVERED |
| `claude/m1c2-review` | 1005eaa54 | 6 | 5 | 0 | 11 | 0 | E | 11 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/m1c3-review` | 20ccc3729 | 10 | 9 | 0 | 3 | 0 | E | 3 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/m2-authorization-package` | 8b25bb5db | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/m2-cloud-review-1` | 761d6bede | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `claude/m2-cloud-review-2` | 59d6f2173 | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/mgharden-review` | 6e9d2f942 | 7 | 6 | 59 | 4 | 7 | H | [MIG] | KEEP branch; Cloud/owner only; never merged by recovery | PROTECTED-OR-MIGRATION |
| `claude/mig-0076-0082-final` | 5b96964eb | 6 | 6 | 19 | 1 | 13 | H | [MIG] | KEEP branch; Cloud/owner only; never merged by recovery | EVIDENCE-DISTINCT-AT-RISK |
| `claude/mig-guard-harden` | dcc05fa2c | 8 | 8 | 60 | 4 | 8 | H | [MIG] | KEEP branch; Cloud/owner only; never merged by recovery | PROTECTED-OR-MIGRATION |
| `claude/mig-s6-review2` | ece66f54e | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `claude/mig-tail1` | 923cfbb52 | 10 | 10 | 23 | 1 | 11 | H | [MIG] | KEEP branch; Cloud/owner only; never merged by recovery | EVIDENCE-DISTINCT-AT-RISK |
| `claude/mig-tail2` | 7da28f89d | 14 | 14 | 30 | 1 | 11 | H | [MIG] | KEEP branch; Cloud/owner only; never merged by recovery | EVIDENCE-DISTINCT-AT-RISK |
| `claude/migguard-review-2` | 1d59106ad | 9 | 8 | 60 | 4 | 8 | H | [MIG] | KEEP branch; Cloud/owner only; never merged by recovery | PROTECTED-OR-MIGRATION |
| `claude/multi-agent-followups` | 18eff2090 | 16 | 16 | 17 | 12 | 17 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `claude/n6-review` | 81d9fa6b8 | 3 | 2 | 0 | 7 | 0 | E | 7 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/n6-review-10` | bfef69379 | 18 | 11 | 0 | 6 | 0 | E | 6 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/n6-review-11` | 431b46a6d | 19 | 11 | 0 | 6 | 0 | E | 6 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/n6-review-12` | c2e4cffdf | 20 | 11 | 0 | 6 | 0 | E | 6 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/n6-review-13` | 6be1f2f11 | 21 | 11 | 0 | 5 | 0 | E | 5 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/n6-review-14` | 61b3a7454 | 22 | 11 | 0 | 6 | 0 | E | 6 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/n6-review-15` | 531542df4 | 23 | 11 | 0 | 4 | 0 | E | 4 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/n6-review-2` | e68925f77 | 4 | 3 | 0 | 7 | 0 | E | 7 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/n6-review-3` | eafb47e30 | 6 | 5 | 0 | 7 | 0 | E | 7 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/n6-review-4` | 7f5358933 | 8 | 7 | 0 | 8 | 0 | E | 8 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/n6-review-5` | ae0818d16 | 10 | 9 | 0 | 8 | 0 | E | 8 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/n6-review-6` | 4a44492d0 | 12 | 11 | 0 | 8 | 0 | E | 8 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | COVERED |
| `claude/n6-review-7` | 753dfd1ea | 14 | 11 | 0 | 6 | 0 | E | 6 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/n6-review-8` | 2c529a0f0 | 16 | 11 | 0 | 6 | 0 | E | 6 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/n6-review-9` | 8b15a86e2 | 17 | 11 | 0 | 6 | 0 | E | 6 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `claude/ops1-rename-review` | 4d1ab40ae | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/p313-review-1` | d8ab9ae3a | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/p38d-review-1` | f0cef2832 | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/p38d-review-2` | cd79e5187 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `claude/p41-review-1` | 0de99480e | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/p41-review-2` | dc457a088 | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/p41-review-3` | 65bc9a262 | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/q-c2-review` | fc3ab064d | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `claude/q-c5-review` | a4cc438c3 | 5 | 5 | 2 | 1 | 2 | H | [INSTALLER] | KEEP; Cloud decision on reconcile H2 | PROTECTED-OR-MIGRATION |
| `claude/q-c9-review` | 47c870073 | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/q-l12-review` | 871e91477 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate | COVERED |
| `claude/q-l356-review` | 95296dd5f | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/q-l7-review` | 5f4e3ed6e | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `claude/qc17-review` | e2327cee7 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `claude/qh2-review-a` | 684ea8b61 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate |  |
| `claude/qh2-review-b` | ed1e04c4e | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate |  |
| `claude/ql10-review` | 3a68cca74 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `claude/ql11-review` | 01c7fda7e | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `claude/ql12-review` | c8ce8b64d | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | COVERED |
| `claude/ql2-review` | e016fb94c | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `claude/ql4-review` | 1421ff0fc | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `claude/ql8-review` | 73a25a543 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `claude/queue-replenish` | 2da9001a5 | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `claude/repo-hygiene-01` | 6adaacd8b | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | EVIDENCE-PRESERVED |
| `claude/session-continuity` | 6c866223e | 2 | 2 | 8 | 0 | 8 | E | [SESSION-TOOLS] | KEEP in bundle; no integration | REJECTED-BY-DIRECTIVE-ARCHIVE-ONLY |
| `claude/tail-review-3` | f6ccd1439 | 5 | 4 | 55 | 4 | 3 | H | [MIG] | KEEP branch; Cloud/owner only; never merged by recovery | PROTECTED-OR-MIGRATION |
| `claude/tail-v2-review` | 31c5a78f7 | 3 | 2 | 55 | 4 | 3 | H | [MIG] | KEEP branch; Cloud/owner only; never merged by recovery | PROTECTED-OR-MIGRATION |
| `claude/v20-fix2` | 50660175c | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `claude/v20-totp-flake` | f543a27b8 | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `codex/file-import-visual-fixture` | 3cf267c8e | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `codex/privileged-approval-read-design` | a7327a77c | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `codex/ui-f1-f6-design-review` | 34046c51b | 0 | 0 | - | - | 0 | B | all 0 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `design-artifacts/revision-3-final` | a2e4d157c | 1 | 1 | 1 | 0 | 1 | F | [R3-ZIP] | KEEP branch; Cloud/owner decision whether to import the zip under design-artifacts; do NOT retire before that | EVIDENCE-DISTINCT-AT-RISK |
| `docs/batch-naming` | 0e1077c58 | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | PROTECTED-OR-MIGRATION |
| `docs/batch0-execution-readiness-supplement` | 0a4de93da | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/handover-2026-12-05` | 0d3426c0d | 3 | 3 | 0 | 4 | 0 | E | 4 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/handover-2026-12-10` | 9fd68e8f2 | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/handover-cloud-to-cli` | 4f2dc4c0d | 6 | 6 | 0 | 8 | 0 | E | 8 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | PROTECTED-OR-MIGRATION |
| `docs/local-sdk-operating-model` | 2ad02c388 | 3 | 3 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | COVERED |
| `docs/local-v3-final-preparation` | 27b0904fd | 3 | 3 | 16 | 0 | 0 | B | 16 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/local-worker-packages` | eb9c01600 | 3 | 3 | 4 | 0 | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) |  |
| `docs/lw-m12-package` | 6544ae2d5 | 9 | 9 | 20 | 0 | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) |  |
| `docs/lw-m15-package` | d9c5af9ab | 15 | 15 | 17 | 1 | 10 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `docs/lw-m6-package` | f9bf7e461 | 4 | 4 | 5 | 0 | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) |  |
| `docs/lw-master-chain` | d7801fc32 | 18 | 18 | 23 | 1 | 16 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `docs/lw-master-launch` | 31e39056b | 17 | 17 | 19 | 1 | 12 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `docs/lw-next-packages` | f32361de0 | 7 | 7 | 8 | 0 | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) | EVIDENCE-DISTINCT-AT-RISK |
| `docs/lw-packages-2` | 3ee5323c0 | 8 | 8 | 19 | 0 | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) |  |
| `docs/owner-auth-package` | 9f972f525 | 4 | 4 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/phase-4-1-plan` | 3771ffa29 | 1 | 0 | - | - | 0 | B | all 1 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate |  |
| `docs/progress-history-752-753` | d90484fb6 | 2 | 2 | 0 | 6 | 0 | E | 6 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | PROTECTED-OR-MIGRATION |
| `docs/review-0055` | 1a2074d61 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-0055-r4` | a43f526ab | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-3.15-s6-draft-2` | 874eb056c | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-3.15-s6-draft-3` | f5eba15d9 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-3.15-s6-draft-4` | 9c4f3b1c3 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-3.15-s6-draft-5` | f4bc22afe | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-3.15-s6-draft-6` | b14ad60f6 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-3.20-0074-rev3` | 885a1a084 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-3.20-0074-rev4` | b9f4bbf49 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-3.20-0074-rev5` | 50553b956 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-312` | a7ea7a8b5 | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-312-rev4` | 463ff3150 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-312-rev5` | 0866d45b7 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-312-rev7` | f9f1deaeb | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-312-rev8` | 305155f90 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-316` | 44526d429 | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-319` | 03fb7da4c | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-324` | c50fe4132 | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-4.2-hsts2-2` | 31521d0e5 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-4156` | 42a0aa382 | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-42-integrated` | fd5e0e9b9 | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-42-l3a` | 6717d91ab | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (3 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-42-l4a` | 71b81638a | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-42-s1` | 66e2c9945 | 3 | 3 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-5.2-h1-fix` | ea4e6632a | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-5.2-h1-fix-2` | dd08fd7f2 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-5.2-security` | 77eee2dcf | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-accounting-m2b` | cff85edcf | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-accounting-m2b-2` | 883ff093d | 3 | 3 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-accounting-research` | 14df83ca6 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-b6` | 7695752c6 | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-batch-d` | 5c2227e8c | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-batch-f` | a0536b4d6 | 16 | 16 | 12 | 12 | 12 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `docs/review-batch3` | e27bfbb78 | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-batch4` | 3f56f2bf8 | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-batch8` | cfe4af788 | 4 | 4 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-batch9-delta` | 3d86b7f28 | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-binary-policy-2` | fae34a832 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-broker-b2` | 89fdfc389 | 1 | 1 | 1 | 0 | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-c7` | 9373f5572 | 4 | 4 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-hardening2` | 9efd396ed | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-licensing-delta` | d6b1018a6 | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate | COVERED |
| `docs/review-licensing-eh` | 8c7c22b00 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-lows-cleanup` | 2eff633d2 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-lw13` | aeeab58fe | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-lw13-foundation-guards` | 6d1999b61 | 4 | 4 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-lwconsole-noprogress` | 726faaf32 | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-lwm1-integration` | e342a5c42 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-lwm2-integration` | a1e23087a | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-lwm3-integration` | efbfd4a12 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-lwm6` | cc048bef5 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-multi-agent` | d9f539086 | 8 | 8 | 10 | 1 | 10 | E | [LAUNCHER] | archive-only; RP-15 owner question (merge-only-check.js) stays with Cloud | LAUNCHER-CHAIN-RP15-REJECTED-BY-DIRECTIVE |
| `docs/review-nc-s7` | f2d6569d5 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-nc-s7-head9f4bf36` | 392c23c19 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-pg-runner` | 916744c1c | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-pg-runner2` | 294885b71 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-pkg-m2b` | 227138be5 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-pkg-purch-d` | eed92b984 | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (2 paths) | none; retire candidate | COVERED |
| `docs/review-pr324-e46272c6` | 4822778c8 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-pr614-r2` | f98deb3f9 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-pr633-r3` | 71043218a | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-pr643-3` | 7aa7b0c72 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-pr672` | 4e0d08226 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-pr691` | 8cefe47fc | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (10 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-pr692` | 2895ebdba | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (25 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-pr719` | 78e603f77 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-pr769` | 41f857da9 | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-pr775-confirm` | d546aa490 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-pr791-e87bf903` | 723564465 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-pr792-7f0ead53` | 387144ef2 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-pr794-56618044` | 7fab8d7d3 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-protected-diffs` | 5fb6b5752 | 2 | 2 | 4 | 0 | 0 | B | 4 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `docs/review-ps-count-fix` | fe0ac62a3 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-r3` | 03542f36f | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-s5-0067` | fbba4e0a1 | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-s6-matcher-parity` | 9be6ce76d | 2 | 2 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/review-strategy-docs` | a2850fa50 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | COVERED |
| `docs/review-v20-fix2` | 0f68f816e | 4 | 4 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate |  |
| `docs/review-wave3` | 9036c8f2c | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/roadmap-backlog-2026-12-08` | 9977bb44a | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | COVERED |
| `docs/security-consolidated-proposal` | 23d485054 | 3 | 3 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (4 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/standing-instructions-2026-12-13` | 4f22b3db1 | 3 | 3 | 0 | 3 | 0 | E | 3 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | EVIDENCE-PRESERVED |
| `docs/ui-wave2-plan` | 5996dbaa9 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate |  |
| `docs/validation-ui-f1-f6` | f179faece | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `feature/4.7-5x-local` | a2326121b | 1 | 1 | 1 | 1 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `feature/local-v3-continuous` | 078a9dea3 | 9 | 9 | 47 | 18 | 30 | D | [LWV3] | KEEP; frontend delta for Cloud (Q-L9 owner, design fidelity review); do not recover the guard or the console scripts | UNRECOVERED-KNOWN-RP04b-Q-L9 |
| `feature/local-v3-launch-candidate` | c73d06c20 | 1 | 1 | 19 | 0 | 0 | B | launcher-chain content already in integration history or the evidence archive (blobs present); launcher chain discontinued (RP-15) | none; retire candidate (bundle holds it) | EVIDENCE-DISTINCT-AT-RISK |
| `feature/mobile-web-slice-4` | 45ac93d82 | 1 | 1 | 5 | 4 | 5 | H | [MOBILE-WEB] | KEEP; frontend delta recorded for Cloud | UNRECOVERED-KNOWN-RP07 |
| `feature/pg-template-db` | af5826bbf | 4 | 4 | 18 | 26 | 18 | H | [PG-TEMPLATE] | KEEP; owner decision RP-06 | UNRECOVERED-KNOWN-RP06 |
| `feature/security-picomatch-retirement` | fe2ee06b1 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (3 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `feature/session-coordination` | a9712de69 | 402 | 400 | 8266 | 5 | 0 | E | [SESSION-LOCK] | RETIRE (owner executes deletion); nothing to recover | NO-MERGE-BASE |
| `feature/session-coordination-test` | 1c7961da1 | 13 | 13 | - | - | 0 | E | [SESSION-LOCK] | RETIRE (owner executes deletion); nothing to recover | NO-MERGE-BASE |
| `feature/session-rotation-review-test-r2931612124` | 9a8c11825 | 9 | 9 | - | - | 0 | E | [SESSION-LOCK] | RETIRE (owner executes deletion); nothing to recover |  |
| `feature/tooling-linux-pg-test-harness` | 8b87ea314 | 4 | 3 | 1 | 1 | 1 | E | [REJECTED-TOOL] | RETIRE |  |
| `integration/chain-with-security` | 85526937e | 0 | 0 | - | - | 0 | B | all 0 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate |  |
| `local/LW-BATCH1-pre-refresh` | bfd6d5fbc | 41 | 0 | - | - | 0 | B | all 41 unique commits are patch-id equivalent to integration commits | none; branch is a retire candidate | COVERED |
| `local/LW-V3` | 9ac163e7b | 53 | 53 | 47 | 13 | 30 | D | [LWV3] | KEEP; frontend delta for Cloud (Q-L9 owner, design fidelity review); do not recover the guard or the console scripts | UNRECOVERED-KNOWN-RP04b-Q-L9 |
| `local/cli-master-05` | e7a8dab36 | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `local/lead-queue` | 5d827a98a | 16 | 16 | 1 | 1 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `local/q-h1-recover-rp04a` | 5b9140cf5 | 2 | 2 | 3 | 0 | 3 | E | [RP04A] | DO NOT integrate; keep branch until owner confirms | SUPERSEDED-ITERATION |
| `local/q-h1-recovery` | 50f70c0de | 5 | 5 | 4 | 1 | 0 | B | 4 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `local/q-h2-recover-session-continuity` | c3aff6912 | 1 | 1 | 8 | 0 | 8 | E | [SESSION-TOOLS] | KEEP in bundle; no integration |  |
| `local/q-l37-c2-wp6` | 17b640ea8 | 2 | 2 | 7 | 1 | 7 | H | [Q-FROZEN] | KEEP; resumes only when the owner lifts the freeze |  |
| `local/q-l42-company-selection` | 99672f5b4 | 3 | 3 | 11 | 1 | 11 | H | [Q-FROZEN] | KEEP; resumes only when the owner lifts the freeze |  |
| `local/q-l43-sync-readonly` | 732dd4e89 | 3 | 3 | 11 | 1 | 11 | H | [Q-FROZEN] | KEEP; resumes only when the owner lifts the freeze |  |
| `local/review-d-2026-12-17` | 865312068 | 2 | 2 | 2 | 0 | 2 | F | 2 document(s) whose exact blob exists nowhere in integration history or the archive | recover verbatim (docs only) |  |
| `measure/a1-record-only` | 257ae6894 | 4 | 4 | 4 | 0 | 0 | E | [THROWAWAY] | RETIRE |  |
| `validation/cand-n6-local` | bbadd721e | 3 | 2 | 0 | 17 | 0 | E | 17 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | SUPERSEDED-ITERATION |
| `validation/merge-gate-green` | 56592af49 | 1 | 1 | - | - | 0 | B | tip tree identical to integration for every path the branch changed (1 paths) | none; retire candidate | EVIDENCE-PRESERVED |
| `validation/merge-gate-red` | 60b234bed | 1 | 1 | 1 | 0 | 0 | B | 1 paths differ from integration only by being absent there, but every blob exists in integration history or the evidence archive | none; retire candidate | EVIDENCE-DISTINCT-AT-RISK |
| `validation/n4-pgfacts` | c92468419 | 1 | 1 | 0 | 2 | 0 | E | 2 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | PROTECTED-OR-MIGRATION |
| `validation/n4-pgfacts-fix` | 4e0ba9235 | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | PROTECTED-OR-MIGRATION |
| `validation/r6-run-b` | 18b3bbb68 | 3 | 2 | 0 | 9 | 0 | E | 9 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | PROTECTED-OR-MIGRATION |
| `validation/r7-run-a` | 233e1af60 | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | PROTECTED-OR-MIGRATION |
| `validation/r8-run-a` | 44cc77a49 | 2 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | PROTECTED-OR-MIGRATION |
| `validation/s6-0076-delta4` | a145808b9 | 1 | 1 | 0 | 20 | 0 | E | 20 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | PROTECTED-OR-MIGRATION |
| `validation/s6-0076-delta6` | e5455b3fe | 1 | 1 | 0 | 20 | 0 | E | 20 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | PROTECTED-OR-MIGRATION |
| `validation/s6-0076-delta7` | b0764d2e4 | 1 | 1 | 0 | 20 | 0 | E | 20 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | PROTECTED-OR-MIGRATION |
| `validation/s6d8-emerg-fix` | 9308d7748 | 1 | 1 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | COVERED |
| `validation/s6d8-emerg-fix2` | b2b03fcdd | 2 | 2 | 0 | 1 | 0 | E | 1 changed paths all evolved later in integration (superseded), 0 paths unique to the branch | none; retire candidate | PROTECTED-OR-MIGRATION |
| `validation/tail-on-lbase` | 2e1233cef | 1 | 1 | 55 | 4 | 0 | H | [MIG] | KEEP branch; Cloud/owner only; never merged by recovery | PROTECTED-OR-MIGRATION |
| `validation/tail-on-lbase-a` | 84a90b307 | 4 | 4 | 55 | 4 | 3 | H | [MIG] | KEEP branch; Cloud/owner only; never merged by recovery | PROTECTED-OR-MIGRATION |

## NOT VERIFIED / limits

* Verdicts for B and E rows rest on blob and patch-id comparison; functional equivalence of an evolved file was not re-tested.
* The three session-lock orphans were classified from their one-file trees; their merge-base-less diff was not run to completion.
* Heads are the 2026-12-19 inventory heads; branches pushed after that are not covered.
* No branch was deleted, moved or merged; deletion remains owner-side.


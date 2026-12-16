# REPOSITORY-HYGIENE-01 register

Owner: claude/repo-hygiene-01 (session_01JFrf3ZBnAJiwKhccGDcYgQ). Updated at every checkpoint. Real counts only.

## Method and caveats
- Audit date 2026-12-16 (UTC). origin/main e1da17897, origin/feature/batch-1-2-cloud d0920a315 (moves; other agents push).
- The agent clone was shallow; `git fetch --unshallow` was run before the final classification (the first pass on shallow history was discarded).
- Ancestry: `git rev-list --count` against main and the batch branch. Content preservation: for every file added or modified by a branch relative to its merge base with main, the blob at the branch tip is compared to the blob of the same path on main or the batch branch (deletions ignored). Commit messages of content-preserved branches are not preserved.
- Retention rules applied: tip committer date within 72 hours, protected branch names (local/*, launch/*, validation/cand-*, claude/phase-*owner, lbm-n6-guards, n6-review-*, lb-master-*, mig-*, cloud-ops-1-*, cloud-warn-triage, feature/batch-1-2-cloud), names in COORDINATION / INTEGRATION-STATUS / AUTONOMOUS-STATE / LOCAL-* / owner-decision packages, names in non-doc files.
- Open PRs at audit time: 0 (REST, state=open). No branch is a PR head.
- Full per-branch table: `CLASSIFICATION-2026-12-16.tsv` (995 rows). Archive manifest: `ARCHIVE-MANIFEST.tsv`.

## Counts
- Initial remote branches: 994 (git ls-remote); 995 after a push by another agent during the audit (includes main).
- Deleted so far: 0.
- Branches audited: 995 (all).

| Category | Count |
|---|---|
| ACTIVE-RETAIN, tip within 72 h (of which 255 already ancestors of the batch branch, 62 ancestors of main) | 565 |
| ACTIVE-RETAIN protected name (older than 72 h) | 3 |
| main | 1 |
| MERGED/ANCESTOR of main, delete candidate A (no operational reference) | 113 |
| MERGED/ANCESTOR of main, delete candidate B (named in owner/migration/operational docs; commits stay in main history) | 33 |
| Ancestor of main, retained (named in COORDINATION / register) | 22 |
| CONTENT-PRESERVED on main or batch, delete candidate A | 86 |
| CONTENT-PRESERVED, candidate B (named in operational docs, or ci/*) | 18 |
| CONTENT-PRESERVED only after the archive PR (review records, QA evidence, security notes) | 103 |
| SUPERSEDED-MODIFIED (files exist later with different content; needs review) | 26 |
| COMPLETED/INCOMPLETE/UNEXPLAINED (needs review) | 25 |

## Deletion candidates (none deleted; awaiting independent confirmation by the lead's reviewer)
- Tier A ancestor (113) and tier A content-preserved (86): see CLASSIFICATION tsv, categories `MERGED/ANCESTOR-DELETE-CANDIDATE-A` and `CONTENT-PRESERVED-DELETE-CANDIDATE-A` (branch, original tip SHA, date). Reference for ancestors: tip is an ancestor of origin/main. Reference for content-preserved: blob-equal on main/batch (method above).
- Tier B (33 + 18): same evidence, but the branch name appears in an owner-decision/migration-authorization package or ci/*; only history text, the commit is in main history for ancestors. Lead decides.
- After the archive PR is merged: the 103 `CONTENT-PRESERVED-AFTER-ARCHIVE-PR` branches (their files are copied verbatim, same blob SHAs, into docs/review-records, docs/QA, docs/security, docs/validation).
- Before every deletion: `git ls-remote` head recheck against the SHA in the tsv; stop if changed.

## PRs
- Archive PR (claude/repo-hygiene-01-archive, base main, docs only): preserves 399 distinct files (about 16 MB; review records, design-fidelity QA evidence, security notes). PR 826 (draft), head e09c451d2. Hosted checks on that head: secret-scan, docs-traceability, ci-guard, guard-selftest success; dependency-scan FAILED and merge-gate failed because of it. Root cause, unrelated to the PR (docs only): new critical npm advisory GHSA-p4f5-76q4-ffq7 against vite 8.3.0 to 8.3.6 (src/frontend/package.json ^8.3.6; fixAvailable 8.3.7), hits every PR to main now (main's own last run 2026-12-14 was green). Needs a vite bump PR by the lead's frontend owner; not done here.

## Eligibility answers (per group)
- Review/evidence branches: scope complete (records), relevant (evidence), no active dependency (older than 72 h, not in registers), no migration/protected file (docs only, `.github`, `tools/verify`, `tools/schema`, migrations excluded), correct target main (docs-only, independent). Excluded from the archive: docs/protected-diffs/* (5 branches, two paths exist in two differing versions), LOCAL-SDK docs and claude/ls-* branches (active Local SDK workstream), phase readiness / UI-WAVE2 plan docs (stale statuses), docs/VALIDATION-MERGE-GATE-RED-2026-12-04.md (deliberately broken link, fails check-docs; branch validation/merge-gate-red retained), ci/diag-* workflows (protected path).

## Retained or blocked with reason (needs lead decision)
- claude/ls-000-package, ls-001-runbook (wip), ls-bundle-transfer, ls-launcher-hardening, ls-blocker-audit-a/b, ls-ls001-rehearsal, ls-mutex-abandon-fix, docs/local-sdk-operating-model: Local SDK workstream (code in scripts/ops/local-sdk, not integrated); Local SDK activation is owner-gated; retain.
- claude/c1-generator-check-steps, claude/protected-diffs-c3-c6, docs/protected-diffs-batch3, docs/review-protected-diffs, feature/4.7-5x-local: prepared protected diffs (owner-authorization packages, never applied); BLOCKED on owner authorization; retain.
- docs/3.13-readiness, docs/3.18-readiness, docs/ui-wave2-plan: stale planning docs; recommend archive under docs/evidence in a later pass or delete after the lead decides.
- feature/mobile-web-slice-4 (2026-11-29, ResponsiveTables card fallback, UI): not in main; likely superseded by later responsive work; INCOMPLETE-USEFUL, recommend Codex UI reconciliation check; retain.
- feature/pg-template-db (PgTemplates, TemplateCloneEquivalenceTests, test infra): not integrated; recommend Cloud PG validation owner check; retain.
- feature/tooling-linux-pg-test-harness, measure/a1-record-only: unmerged PR 85 / measurement records (2026-11/12-01); evidence not in main; recommend archive in a later pass.
- claude/v20-fix2, claude/v20-totp-flake, claude/purchasing-s2-lows, codex/privileged-approval-read-design (PrivilegedAccess, protected): modified files exist later in targets; need a diff review whether superseded.
- docs/handover-*, docs/progress-*, docs/review-batch3/4/8/9, docs/review-42-s1, docs/standing-instructions-2026-12-13, docs/batch-naming, docs/coord-rm7c-3-2026-12-09, docs/phase-4-1-plan, docs/roadmap-backlog-2026-12-08, integration/chain-with-security: living or review documents whose files were later edited on main/batch; probably superseded; need per-branch diff review before deletion.
- design-artifacts/revision-3-final: holds the Revision 3 design reference archive named as the binding design reference; RETAIN.
- ci/diag-e2e, ci/diag-pr: diagnostic CI branches (protected path); abandoned since 2026-11-16; lead decision.
- feature/session-coordination-test, feature/session-rotation-review-test-r2931612124: no common ancestry with main (session-lock test debris); lead decision.
- validation/merge-gate-red: validation evidence branch; retain.

## CI failures investigated / review findings / forgotten work recovered
- dependency-scan failure on PR 826 diagnosed (above), not caused by the PR. Review findings: none yet. Recovered: 399 evidence files (archive PR, pending).

## Roadmap items completed or recovered
- None (no roadmap phase work in scope; forgotten-implementation candidates listed above are pending the lead's assignment recommendations: mobile-web-slice-4 to Codex UI track, pg-template-db to Cloud PG track, ls-* to Local SDK workstream).

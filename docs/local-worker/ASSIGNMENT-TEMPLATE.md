# Assignment package template (Cloud lead, Local, Codex)

Header: package id, assignee, base (`origin/main` SHA at audit stamp), branch, state file, rules reference (the "How to work" items of `ASSIGNMENT-LW-M2.md`), allowed paths, forbidden paths, stop conditions, authority statement.

## Pre-assignment audit (MANDATORY; procedure `docs/PRE-ASSIGNMENT-AUDIT.md`)
- Audit stamp: `origin/main` = `<sha>` at `<UTC time>`; final recheck before launch: `<sha>` at `<UTC time>` (redo the audit if either moved).
- Command: `node scripts/ops/pre-assignment-audit.js --slices <file> --prs-json <file>`; audit file committed with this assignment: `docs/local-worker/AUDIT-<package>-<date>.md`.
- Table, one row per slice: final class (NOT IMPLEMENTED, PARTIALLY IMPLEMENTED, IMPLEMENTED BUT UNWIRED, IMPLEMENTED BUT INACTIVE, IN PROGRESS, COMPLETE) | evidence `path:line @short-sha` | missing parts (the ONLY scope assigned).
- Overlapping branches, open PRs, delivered `local/*` packages, running agents or Local workspaces, with the owner contacted and the answer recorded (SendMessage or `docs/COORDINATION.md` row).

## Existing components to REUSE (do not rewrite)
| Component | Path | Commit | How to use it |
|---|---|---|---|
Reviewers compare the delivered diff against this list: a parallel re-implementation of a listed component is a finding.

## Scope (only genuinely missing parts), phases, tests required, acceptance criteria, allowed paths, forbidden, stop conditions, blocked-reporting file, authority
(as in the existing assignments, for example `ASSIGNMENT-LW-M6.md`)

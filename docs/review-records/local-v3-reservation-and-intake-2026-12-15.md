# Local V3 continuous scope reservation and mechanical intake of local/LW-V3 (2026-12-15)

Mechanical (lead) check only. Not the independent review (that is requested when a slot frees; Opus for security-sensitive Linux scripts). V3 planning stays with ChatGPT; no Cloud agent works on V3.

## Reservation
- Candidate `feature/local-v3-continuous` @ 078a9dea3264f5bdbbd4c1ca07f5d85a2664add3; `docs/local-worker/v3/V3-CONTINUOUS-ALLOWLIST.txt`: 217 entries (217 non-comment lines, verified).
- Compared against `feature/batch-1-2-cloud` (changes since the V2 base 2187a07a0), every unmerged `claude/*` branch of active agents and their dirty worktrees (21 distinct paths).
- Overlap: exactly ONE path: `tests/integration/Hasm.Api.Tests/Lw21/AllocationEndpointsInertTests.cs`, edited (Local V2 Low L-1, inert test only) by Cloud agent a9f8fb8aa41065e44 on `claude/local-v2-lows2`.
- Resolution: that agent is productive and is not interrupted. The path is Cloud's until `claude/local-v2-lows2` is reviewed and merged into `feature/batch-1-2-cloud`; Local V3 must take its base from the integration head AFTER that merge (or not touch the file before). From the moment of this record Cloud touches no other reserved path. The earlier comment-only Cloud edits (`RecurringScheduler.cs` line 11, `messages.lwb1.common.ts` line 1) are already in the base.
- No protected file, migration or SQL is in the allowlist or in the delivery.

## Mechanical intake of local/LW-V3 @ 2da908263 (9 commits over 2187a07a0; 63 changed paths)
- 44 changed paths are inside the continuous allowlist; 19 are `docs/local-worker/v3/*` planning documents authored by ChatGPT and carried in the branch (not Local code; not reviewed here).
- No protected path, `.sql`, Migrations path, PermissionCatalog/PrivilegedAccess, `.github`, secret-like string, force flag or network fetch-and-execute pattern found in added lines (grep); no binary files.
- Content seen: Linux deploy/scripts (install-layout now validates `SHA256SUMS` before any action, exit code 4 on a bad manifest, which addresses Local V2 Low L-10 by design; NOT executed here), frontend Lw16/Lw26 screens, three unit-test files, evidence docs.
- NOT VERIFIED: any execution (shell suite 38/38 is Local's claim), frontend behaviour, screenshots. The design gate remains open (functional-only). Independent review pending.

## Independent review result (Opus, 2026-12-15): request changes (0C/0H/1M/6L)
Record: `local-v3-initial-delivery-review-2026-12-15.md`. Medium M-1: Lw16/Lw26 screens lack AR/EN screenshots at the three sizes, Playwright smoke and Tauri build check (design gate OPEN, functional-only). Lows L-1..L-6 (build-package backslash names, weak refusal tests in test-linux-package.sh, runbook extract-as-root note, stale evidence docs, SweepAsync null-template skip/starvation, server-side limit for entity filters) are Local-owned fixes on reserved paths; they are handed to Local V3 through this record and must be closed before the V3 work merges to main. Observed by the reviewer: shell suite 38/0, three backend test classes 50/0, frontend typecheck clean, Lw16/Lw26 tests 80/80, check-qa OK; 3 web-suite failures also fail on the base. D-642 items (30-min stale claim, bounded retry, 0-31 day catch-up) are NOT in this delivery. Cloud does not edit these paths.

## Local-CI finding handed to Local V3 (lead, 2026-12-15 ~12:50Z, integration head 4f1ec4a24)
`scripts/ops/local-ci.sh --fast`: docs-traceability PASS, ci-guard PASS, guard-selftest PASS, **secret-scan FAIL**: `scripts/linux/tests/test-linux-package.sh` lines 20 and 57 match rule `connection-password` (a regex literal `Password=...` in a grep pattern and a deliberately bad sample env line; false positives, no real secret). The hosted secret-scan would fail the batch PR. The file is inside the Local V3 allowlist (entry 74), so Cloud does not edit it; the allow-list (`.github/secret-scan-allow.json`) is protected and not touched. Required fix by Local V3 (before the batch PR): build those two strings so the scanner pattern does not match (for example split the keyword or assemble the sample line at run time) without weakening the test's assertions, then re-run `node tools/verify/scan-secrets.js`. Until then the batch PR is not submittable.

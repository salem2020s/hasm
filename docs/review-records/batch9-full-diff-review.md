# Independent full-diff review: origin/batch/9-local @2156d131 vs main 9c9b876d
Reviewer: independent Claude Opus agent, read-only (git diff/show/grep; no build/test/PG/CI).
Batch = 5.2 H-1 (586727ec) + 4.2 HSTS2 (dddcbb53) + 3.27 M2a/M3 (fcee7ce4) + 4.4 evaluators/fact readers (1c459217) + backend.yml registry header 3145->3153.

## Verdict: APPROVE WITH CONDITIONS (settle M-1, M-2, M-3 before PR)
Merge integrity OK (all four merge commits have empty combined diff; shared files Program.cs, errorCodes.test.ts, backend.yml consistent). Inertness OK for 4.2/3.27 (no SQL, endpoints, DI; only Hasm.Admin references); D-569/D-214 untouched; D-580 defined once, D-581 free. Registry OK statically: script sum 3153 over 542 classes = header; PostgresFact deltas ApprovalFrameworkTests 23->24, SecondAdministratorBootstrapTests 11->14, UpdateLivePreflightReaderTests new 4; raise-only.

## Findings
- M-1 (4.4) UpdateLivePreflightReader.cs:92 FreeBytes uses DriveInfo(Path.GetPathRoot(...)): measures the path root, not the volume holding --install-dir; install_space_insufficient can falsely pass on separate mounts. Not covered by tests.
- M-2 (coordination) docs/COORDINATION.md:209 reserves src/frontend/** and messages*.ts for Codex (row UI-MOD-BATCH-1 never closed). Batch adds messages.migration.ts/.test.ts and edits messages.ts, errorCodes.test.ts, orchestrate.mjs. Content fine (12 new keys, AR/EN parity, glossary). Needs row closed or Codex/owner acknowledgement.
- M-3 (4.4) Program.cs:829-854 changes behaviour of existing update-preflight (still read-only; refuses on unreadable facts) and no test exercises the command wiring/options.
- L-1 update-verify silently accepts --install-dir/--db-space-ack (shared parser; usage text omits). L-2 errorCodes.test.ts:94 tripwire omits new 4.4/3.27 classes. L-3 read-only proof checks the SQL setting, not OpenReadOnlyAsync. L-4 PHASE-4.4.md bullets contradict (append-only).
- Info: errorcodes test "has no code translated in one language only" may hit the 5000 ms default on hosted runners (not changed here).

## NOT VERIFIED
Build, tests, PG, hosted CI; pg-shard discover/check-shard/verify (DP-02 (b)) on exact head; compile of new code; global glossary test; M-1 DriveInfo behaviour (reasoned, not run).

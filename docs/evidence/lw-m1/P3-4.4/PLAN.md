# P3 Phase 4.4 plan (LW-M1)

Scope: the file-level apply and rollback engine after a successful preflight; database steps and the 4.3 backup behind interfaces; inert.

| # | Task | Files | Tests | Done criteria | Risks |
|---|---|---|---|---|---|
| T1 | Path-safe staging of a verified package | Updates/UpdateStaging.cs | traversal, absolute, link, tamper, existing folder | no write outside root; digests re-checked | symlink handling per OS |
| T2 | Durable hash-chained journal with torn-tail tolerance | Updates/UpdateApplyJournal.cs | edit/delete/reorder, torn tail, perms | corrupt chain refused | fsync of directory not done (documented) |
| T3 | Step engine: forward, automatic rollback, resume, point of no return | Updates/UpdateApplyEngine.cs | crash at every record, rollback of rollback | consistent state after every crash point | idempotence of compensations |
| T4 | File steps: marker, backup hook, stage, install, atomic pointer, health hook | Updates/UpdateFileSteps.cs | end-to-end with signed package | previous version untouched | tampered intent (regex-guarded) |
| T5 | Commands (new file, unwired) | Updates/UpdateApplyCommands.cs | validation, inert refusal, status | no side effect without ports | Program.cs hook left for Cloud (NEEDS N-8) |
| T6 | Docs | PHASE-4.4.md notes, NEEDS, DONE | n/a | | |

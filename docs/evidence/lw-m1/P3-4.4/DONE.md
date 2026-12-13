# P3 Phase 4.4 DONE

Delivered (file level, inert): staging, journal, engine (apply, automatic rollback, resume, forward-only after the point of no return), file steps, hooks (backup, health, database steps), commands logic with `update-status` read-only and the mutating commands refusing without ports. Not delivered: see NEEDS N-8, N-9.

Tests: `UpdateApplyEngineTests` 48/48 passed (unit, Linux). Whole `Hasm.Infrastructure.Tests` 4860/4860 passed. No PostgreSQL tests (no database access in this slice).
Defect found and fixed in my own engine: ForwardFailed state (see PHASE-4.4.md note).
NOT VERIFIED: Windows behaviour (symlink test skipped there, atomic rename semantic relied on `File.Move(overwrite)`), directory fsync after rename, behaviour against real 4.3 backup code, wiring in `Program.cs`.
Open question: should a failed forward step after the point of no return auto-retry? Current: operator runs `update-rollback`/resume, which retries forward.

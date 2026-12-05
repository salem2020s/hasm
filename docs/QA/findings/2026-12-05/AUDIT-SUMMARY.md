# Read-only quality audit 2026-12-05 — findings index

- Branch: `audit/weekly-budget-2026-12-05` (base: `origin/main` 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0)
- Authorized by the owner with the remaining weekly allowance. READ-ONLY: no production code, migration, test, CI/workflow, handover or lock changes; no PR merges; no owner decisions approved.
- Status of every finding is **unvalidated** until the next development session re-verifies it, de-duplicates it and decides whether to add it to the roadmap.
- Classification: **Confirmed defect** (reproduced from code/evidence), **Suspected issue** (plausible, not proven), **Improvement** (no defect).
- Severity scale: Critical, High, Medium, Low (repository scale).
- Each finding: one file `F-<nnn>-<slug>.md` in this folder.

## Index
| ID | Severity | Class | Area | Title | Owner approval needed |
|---|---|---|---|---|---|

## Candidates examined and discarded (do not re-investigate)
- Heuristic scan "company endpoint handlers without `ResolveActor`" (101 hits): FALSE POSITIVE. Handlers such as `JournalEndpoints.Post/Submit/Reverse` delegate through a local `Run(...)` helper that calls `AccessEndpoints.ResolveActor` and reads `If-Match` (JournalEndpoints.cs ~L126-L140). Pattern used across the Company endpoints; a per-file check is still worthwhile for files with no `Run` helper.

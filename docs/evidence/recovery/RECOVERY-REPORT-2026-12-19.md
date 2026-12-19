# Recovery report 2026-12-19 (Agent 4)

Destination branch: `local/recovery-2026-12-19` (local worktree; NOT pushed, see limitations). Base: `origin/feature/batch-1-2-cloud` @ 21398cd71. Nothing here is merged or reviewed yet; the independent review is Agent 5's.

## Recovered items
| # | Item | Original branch | Original commit | Destination commit | Type | Operational | Review status |
|---|---|---|---|---|---|---|---|
| 1 | P18-T3 system 0050 operational presets review record | `local/review-d-2026-12-17` | 8c69fa28c | dd937d1d2 | documentation | no (evidence) | none yet (historical record; its own verdict was request changes) |
| 2 | P18-T4 scoped preset grant delta review record | `local/review-d-2026-12-17` | 865312068 | 4cb830d35 | documentation | no | none yet |
| 3 | LB-M N2/N3 delta review record | `claude/lbm-n23-delta-review` | 9a9c2a8e6 | 48ce927bc | documentation | no | none yet |

All three were checked for personal paths and account names (none). No code was recovered: see the survey for why (RP-04a rejected by its Opus review; remaining code is owner-blocked or frozen).

## Examined and deliberately not recovered
RP-04a (`local/q-h1-recover-rp04a`, rejected H1), Q-L42/Q-L43/Q-L37 (D-679 freeze), mig-guard and tail family (protected), `feature/pg-template-db` (RP-06 owner decision), LW-V3 slice E and mobile web (Cloud frontend), launcher chain (RP-15), `design-artifacts/revision-3-final` (decision needed, sole copy of the design zip).

## QA-001 (Task C, code fix, not a recovery)
Commit a6a9f6fcf: `scripts/windows-preview/setup-test-environment.ps1`, `setup-helpers.ps1` (new `Select-HasmApiChild`), `test-setup-helpers.ps1`. Root cause reproduced read-only under Windows PowerShell 5.1: `Set-StrictMode -Version Latest; @(<empty CIM result>)[0]` throws "Index was outside the bounds of the array." Same pattern was fixed in `upgrade-hasm.ps1` by bc50d7c15 but not here. Validated: parse of the three scripts, `test-setup-helpers.ps1` and `test-validators.ps1` pass under 5.1 from an isolated temp copy. NOT VERIFIED: end-to-end provisioning (needs a disposable PostgreSQL and the package; Preview 17 environment untouched). Follow-up, not changed: `@(Invoke-Psql ...)[0]` at `upgrade-hasm.ps1` lines 533, 540, 567, 994 would throw the same message if psql returned no output (fail-closed, unhelpful message).

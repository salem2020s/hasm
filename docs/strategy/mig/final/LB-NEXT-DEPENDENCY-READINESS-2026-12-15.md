# LB-NEXT dependency readiness (Cloud lead view, 2026-12-15)

Scope: dependencies and conflicts only. The Local assignment, its seven phases and the runtime stay with ChatGPT; Cloud neither prepares nor trims that assignment. A partial Local package is NOT admitted: every phase must be executable inside ONE pinned assignment, so the readiness of ALL listed areas gates the launch. Status words are strict: SOURCE (code/design exists), AUTHORIZED, VALIDATED (PostgreSQL), MERGED, ACTIVE. Today no migration is AUTHORIZED, none VALIDATED on the r6 bytes, none MERGED, no posting gate ACTIVE.

## 1. Area by area
| Area | Schema/dependency | State | What Local can do now | Remaining blockers |
|---|---|---|---|---|
| Report designer persistence | company 0077 (r6 `2cefaa6a`) | SQL reviewed (r4 bytes; r6 equivalence verified), NOT validated, NOT authorized | application code against the schema candidate, inert (no Program.cs/DI wiring: Cloud) | exact-hash authorization; Run B; wiring slice |
| Stock reservations | company 0078 (`af45f5e1`, r7; r6 `13e8f2ba` VOID, D-669) + R-CAT-1 catalogue codes (OA-07, protected) | D5-M1 closed (Opus); QR7 guard and resolution-store facts exist, NOT run in isolation on r6 | domain/application code, tests against candidates | authorization of 0078 and R-CAT-1; D-214 posting gates stay closed; Q-R7 allow-list owner item; Run B |
| Recurring documents | company 0079 (`9f07a9ce`) | SQL reviewed, NOT validated | application code (catch-up window storage default is the lead's, recorded) | authorization; Run B; commercial document types activation (3.13) |
| FX rate sources | company 0081 (`986b996d`) | SQL reviewed, NOT validated | rate-source code, fail-closed | authorization; FXQ-6 owner decision (codes `company.fxclassification.approve` and spot/estimated confirmation, both privileged, in no preset): until answered classification approval and spot/estimated confirmation are REFUSED by design |
| Purchasing and sales | commercial framework 3.13, receivables allocations, cheque register | in progress, many slices merged but NOT activated; allocation panel host is a PROPOSAL (DS-17 OQ-1/OQ-9), routes mapped but NOT OPERATIONAL | UI/application slices that do not post | D-214 posting gates closed (staged activation instruction form OA-20 is the owner's); protected preset grants (`company.receivables.view`, `company.cheques.view`); cheque identity (0083), re-presentation (0084) owner questions; DS-16 G1 design fidelity gate |
| QA | local PostgreSQL, Playwright, Tauri | Cloud run 1797356719: 6 of 8 shards passed on the OLD delta-8 bytes, shard 6 had ONE test defect (fixed, rerun in progress); no hosted CI exists (no PR); Windows/Tauri native NOT VERIFIED | local validation of r6 branches (see `LOCAL-VALIDATION-R6-2026-12-15.md`) | r6 Run A/B results; screenshots in both locales; the `lwb1` catalogue QA failures are Local-owned |

## 2. Cloud-side items that must land BEFORE one pinned assignment can be launched (the base Local needs)
1. Corrections of the Local delivery LB-1/LB-2/LB-3 (branches `claude/lb1-corrections`, `claude/lb-corrections`): source written, builds/tests/mutation proofs HELD while Cloud PostgreSQL ran; then independent delta review, then merge into the integration branch. Local's base (`2224d4f0`) lacks `6bbd17df4` and the corrected texts: Local must start from the integration head AFTER these merge.
2. Migration chain 0076..0082 contiguous (D-668) with r6 hashes; owner exact-hash authorization PENDING; PostgreSQL Run A/B PENDING (Cloud rerun in progress; Local WSL runs authorized in parallel).
3. Stage persistence 0085, evidence retention 0086, cheque B 0084: designs approved by independent review, node/static only; owner questions consolidated in `company-tail/OWNER-REQUEST-CHEQUE-AND-RETENTION-DECISIONS-2026-12-15.md`. These are NOT inputs Local can code against production DBs yet (no SQL installed; provisional numbers).
4. Cloud-owned wiring (Program.cs, DI, permission catalogue, registry lines, matrix rows) for LB-2 store registration and LB-3 endpoints after the corrections are reviewed.

## 3. Reservation conflicts (Local reserved paths versus Cloud work)
- `Hasm.Infrastructure/Updates/**`, `Hasm.Admin/Commands/*.cs`, `BankReconciliation/Source/**`, `OfflineDrafts/**`, `Hasm.Api/LocalWork/OfflineDrafts*.cs` and matching tests are Local-reserved; the Cloud correction branches edit exactly these (bounded corrections under the owner directive, not a restart of Local). CONFLICT: Local must not start work on these paths from an old base; the pinned base must be the integration head after the corrections merge.
- Protected files remain Cloud/owner-only: migrations and generators (`tools/schema/**`), `.github/**`, PermissionCatalog/PrivilegedAccess, CLAUDE.md. Local writes migration REQUESTS, never SQL.
- Provisional numbers 0083..0087: any use of them in Local work is void on renumbering.
- Never fold in the 14 stale paths of `local/LW-V3`.

## 4. Readiness verdict
NOT READY for a single complete pinned launch today. Hard prerequisites: corrections merged (Cloud, in progress), r6 PostgreSQL evidence on the exact bytes (Cloud rerun plus Local WSL), and the owner's decisions on the exact-hash authorization and the consolidated request. Everything else in the table is development-startable but not activatable.

Preparation of the Local batch (task inventory, dependency map, stop-risk audit, owner-authorization list): `LB-NEXT-LOCAL-BATCH-PREPARATION-2026-12-15.md` (documentation only; launches and authorizes nothing).

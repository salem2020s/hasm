# LB-MASTER-01C - owner-mediated launch and validation commands (Cloud lead, 2026-12-16)

Status: PREPARED. Nothing here is executed by an agent. Not a launch authorization: the launch happens only when the owner publishes the ref and starts the console. Cloud NEVER publishes `launch/*` before the owner's instruction.

## 1. Immutable facts (verify before using)
- Launch commit (the Local base): `32c9d8604c535d8917ec00c3f7331687f6106cd2` (tree `f60236705c1db07de1bc2db248b45d7a97e5bf6e`), remote branch `validation/cand-final` (non-PR). Four linear commits on Local `3a741ace16b43c2379a0a21c892f80d4eb7ac16d`: N-6 guards (`601742cc`, ROUND-6 REVIEW PENDING), approved N-3 contract, approved N-8/N-9 (`1ac793bb`), inputs (documents only), launch files (documents only). No merge commits. Code candidate `e9fba2ad49c2db07d426d3ef3b6524d1c4cd2eac`; the two later commits change only `docs/**` (verified: 0 non-docs files).
- Admission: `docs/local-worker/next/LB-NEXT-ADMISSION.json` (status APPROVED_FOR_LAUNCH, 7 phases, 22 exact `.cs` + `docs/evidence/lb-next/**`), assignment `docs/local-worker/next/LB-NEXT-ASSIGNMENT.md`, `assignment_sha256` `08d86e78e24327c95a40dad94252590b33bb0e9676561dcacf690ab474f4df72`. Real `manifest_error` -> None, `validate-continuation.py` PREFLIGHT OK on the inputs commit `3aaf7025112460affd3f168d2a9e2a6f479706a7`.
- Quick self-check on the owner machine (no agent): `git rev-parse 32c9d8604c535d8917ec00c3f7331687f6106cd2^{tree}` must print the tree above; `sha256sum docs/local-worker/next/LB-NEXT-ASSIGNMENT.md` must print the assignment hash above.

## 2. Publish the launch ref (owner decision; lead runs it only on the owner's instruction)
```
git push origin 32c9d8604c535d8917ec00c3f7331687f6106cd2:refs/heads/launch/lb-master-01c
```
Verify with `git ls-remote origin refs/heads/launch/lb-master-01c` (must print the SHA). The workspace preparation (new `local/lb-next` worktree from this ref, the existing worker workspace moved aside by the owner, never archived or replaced by an agent) uses the SAME existing preparation procedure that produced the LB-MASTER-01 workspace from `launch/lb-master-01` (`838cf953`); that script and its arguments are owned by technical management and are NOT restated or changed here (NOT VERIFIED by Cloud for this ref). Local's earlier work is inside the base (it is `3a741ace`).

## 3. Start prompt for Local (paste once as the first console message)
```
LEAD-CONTINUATION LB-MASTER-01C (one message). Your base contains your delivery 3a741ace plus the Cloud corrections: N-6 guard fixes, the approved N-3 recurring contract and the approved N-8/N-9 reconciliation. Read docs/local-worker/next/LB-NEXT-ASSIGNMENT.md completely, then docs/local-worker/next/LB-NEXT-ADMISSION.json (your only write scope). Do Part A first, items A1-A9 in the order of the assignment (A1 first: SqlRecurringTemplateStore on the N-3 Claim/Edit contract with PostgreSQL facts through scripts/test-pg/local-pg-test.sh), then the wiring request file. All inputs are in your workspace (assignment section 9); never fetch. MANDATORY BUDGET CHECKPOINT S1: after Part A and the wiring request file STOP: record the owner budget approval as a genuine, explicit DEPENDENCY for every remaining Part B phase (M2-RES-01, M2-RES-03, M2-FXS-03) in STATE/PROGRESS/METRICS, commit that evidence through the existing mechanism, and finish with status WAITING_DEPENDENCIES so the console stops API requests until the owner answers; do not start Part B and do not continue autonomously past S1 before the owner's go. Remaining budget is limited; read each file once, targeted tests per slice, the full Hasm.Infrastructure.Tests project once at the end. Every refusal fails closed; never substitute zero, a latest value, an estimated rate or a guessed actor. No protected file, migration, wiring, registry or tool change; no merge; no push. Commit through the existing mechanism after every verified slice.
```

## 4. Owner-side validation of the launch commit (parallel with Local; LOCAL EVIDENCE; does NOT delay the launch under Option 2)
Use a NEW clone (not the Local worker workspace):
```powershell
$Distro = "HASM-Worker"; $Dir = "~/hasm-validation-final"
wsl -d $Distro -- bash -lc "test -d $Dir || git clone --no-checkout https://github.com/salem2020s/hasm.git $Dir"
wsl -d $Distro -- bash -lc "cd $Dir && git fetch origin validation/cand-final && git checkout --detach 32c9d8604c535d8917ec00c3f7331687f6106cd2 && git rev-parse HEAD && git status --short | wc -l"
```
Expected `32c9d8604c535d8917ec00c3f7331687f6106cd2` and `0`.
```powershell
wsl -d $Distro -- bash -lc "cd $Dir && dotnet restore src/backend/Hasm.slnx --nologo -v q && dotnet build tests/unit/Hasm.Infrastructure.Tests -c Release --no-restore --nologo -v q && dotnet test tests/unit/Hasm.Infrastructure.Tests -c Release --no-build --nologo -v q"
```
Pass: 0 build errors, Failed 0, Skipped 0; Cloud reference Total 7805 / Passed 7805.
```powershell
wsl -d $Distro -- bash -lc "cd $Dir && scripts/test-pg/local-pg-test.sh --class MasterReportDesignerAtomicCreatePgTests --expect MasterReportDesignerAtomicCreatePgTests=3 --workers 2"
wsl -d $Distro -- bash -lc "cd $Dir && scripts/test-pg/local-pg-test.sh --class MasterSalesDraftImmutabilityPgTests --expect MasterSalesDraftImmutabilityPgTests=4 --workers 2"
wsl -d $Distro -- bash -lc "cd $Dir && scripts/test-pg/local-pg-test.sh --class MasterSupplierClearingSqlTests --expect MasterSupplierClearingSqlTests=7 --workers 2"
```
Pass for each: gate PASS, executed == expected, skipped 0, loopback 127.0.0.1:5433 only. Send back: `git rev-parse HEAD`, the unit summary line, the three gate lines, failing names if any.

## 5. Cloud evidence for the same SHA (recorded by the lead)
Targeted Cloud PostgreSQL (shards 2, 5, 8: the report-designer and runtime-role classes around the N-9 `createDisabled` path) via `scripts/test-pg/cloud-validate.sh`: result recorded in `LAUNCH-RECORD-LB-MASTER-01C.md`. Full PostgreSQL validation of the exact SHA runs in parallel with Local development (Option 2).

## 6. Known open items at launch (documented; each is resolved before integration)
N-6 guards: round 6 REQUESTED CHANGES on `601742cc` (M-15/M-16/L-11 closed; open M-17 raw-text setter regex, M-18 invisible Cf characters in identifiers, Lows L-12/L-13; record `lbm-n6-guards-round6-review-2026-12-16.md`); a round-7 fix is in progress and joins at Cloud integration, NO approval is claimed and the owner decision that N-6 approval is not a launch prerequisite applies (findings documented here and resolved before integration); limits in `docs/evidence/lbm-n6/N6-REPORT.md`; the batch diff against `main` also lists protected files (CLAUDE.md, backend.yml) that need their recorded owner authorization at the batch PR; N-8/N-9 Lows N-L1..N-L3 and the GRNI all-suppliers permission-code question (owner/lead, L-1) stay open; MigrationGuard hardening, TAIL, N-2, N-10 and OPS-1 are separate workstreams and do not touch this scope; Windows/Tauri NOT VERIFIED.


## PostgreSQL class execution (verified facts, no registry change authorized)
- `.github/workflows/backend.yml` registry on the candidate contains none of `MasterReportDesignerAtomicCreatePgTests`, `MasterSalesDraftImmutabilityPgTests`, `MasterSupplierClearingSqlTests`. The Cloud wrapper `cloud-validate.sh` accepts only the filter that `pg-shard.js` emits from the registry (foreign terms are refused), so a Cloud shard pass does NOT execute or validate these three classes and must never be read as such.
- Their execution and counts (3, 4, 7) are established only by the owner-side sanctioned run `scripts/test-pg/local-pg-test.sh` with class-exact filters (commands above); the TRX must show executed = expected and skipped = 0. Until that evidence exists they are NOT VERIFIED. DP-02 registry lines stay a later, separately reviewed Cloud step.

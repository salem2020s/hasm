# Owner-side validation task 1 (2026-12-16) — LOCAL EVIDENCE only

Not an authorization, not hosted CI. Uses only existing scripts. Separate clone: the Local worker workspace is NOT touched.

- Candidate (immutable): `ca0781608d2edac3f13374554314b26041d94261` = Local `3a741ace16b43c2379a0a21c892f80d4eb7ac16d` + N-6 guard corrections (`ed63a22a`, round-4 review pending) + approved N-3 recurring contract (`10959d07`). Two linear commits, no merges.
- Remote branch: `validation/cand-n6-local` (its tip `bbadd721ec32a19881a7497e6e04924b79c4feea` additionally holds the UNREVIEWED N-8/N-9 step; do NOT validate the tip for task 1).
- Not for validation yet: N-8/N-9 (review found a High; fix in progress) and the final continuation base.

## PowerShell (adjust the two variables)
```powershell
$Distro = "HASM-Worker"                      # your WSL distro
$Dir    = "~/hasm-validation"                # a NEW directory, not the Local worker workspace
wsl -d $Distro -- bash -lc "test -d $Dir || git clone --no-checkout https://github.com/salem2020s/hasm.git $Dir"
wsl -d $Distro -- bash -lc "cd $Dir && git fetch origin validation/cand-n6-local && git checkout --detach ca0781608d2edac3f13374554314b26041d94261 && git rev-parse HEAD && git status --short | wc -l"
```
Expected: `ca0781608d2edac3f13374554314b26041d94261` and `0`.

## Task 1a — full Infrastructure unit suite
```powershell
wsl -d $Distro -- bash -lc "cd $Dir && dotnet restore src/backend/Hasm.slnx --nologo -v q && dotnet build tests/unit/Hasm.Infrastructure.Tests -c Release --no-restore --nologo -v q && dotnet test tests/unit/Hasm.Infrastructure.Tests -c Release --no-build --nologo --logger 'trx;LogFileName=unit-ca078160.trx' --results-directory ~/hasm-validation-results/unit-ca078160 2>&1 | tail -15"
```
Pass criteria: 0 build errors; Failed 0; Skipped 0; Passed == Total. Cloud reference for the N-6 part: 7745 total/passed on Local 3a741ace + N-6 only; this candidate adds the N-3 contract tests, so the total must be larger than 7745 (report the exact number). The three former guard tests (`PurchasingNoPostingScanTests`, `EngineCallerEnumerationTests`, `ReportDesignerFormulaTests`) must be in the Passed list.

## Task 1b — Local's supplier-clearing PostgreSQL class (7 facts, not in the Cloud registry yet)
```powershell
wsl -d $Distro -- bash -lc "cd $Dir && scripts/test-pg/local-pg-test.sh --class MasterSupplierClearingSqlTests --expect MasterSupplierClearingSqlTests=7 --workers 2"
```
(Needs restored NuGet packages; `local-pg-test.sh` builds with `--no-restore`, so task 1a's restore must have run in this clone.) Pass: gate PASS, executed 7 == expected 7, skipped 0, loopback 127.0.0.1:5433 only (never 5432).

## Evidence to send back
Commit SHA printed by `git rev-parse HEAD`; the unit summary line (Total/Passed/Failed/Skipped); the `local-pg-test.sh` final gate lines; the failing test names if any. LOCAL EVIDENCE for that SHA only.

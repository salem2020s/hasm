# F-415 Section 11 tells the owner to roll back on exit 5, while exit 5 is the NORMAL result of an upgrade from the Administrator shell the documents prescribe; the two-shell flow is only in an evidence section

- **Finding ID:** F-415
- **Title:** Contradictory exit-5 guidance and an unexplained elevated/non-elevated shell switch in the upgrade path
- **Severity:** Medium (a correct upgrade can be rolled back by an owner who follows section 11 literally; rollback restores databases, so it is not data-destroying but wastes the upgrade and may confuse the state)
- **Classification:** Confirmed defect (documentation contradiction, untested path)
- **Area:** Windows internal preview, installation friction, upgrade
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0 (audit branch 7aba3b18ec1e95a5be2cc9775012788702b655e2)

## Affected components
- `docs/WINDOWS-PREVIEW-2026-12-05.md:23` (quick start step 7), `:80-85` (section 6), `:212` (checklist 13), `:233` (section 11 item 4), `:110` and `:94` (NOT RUN)
- `docs/WINDOWS-PREVIEW-RUN-16.md` section 3a (branch `origin/docs/windows-preview-16`; says nothing about shells or exit codes)
- `scripts/windows-preview/upgrade-hasm.ps1:14-20, :656, :949-954, :1038-1040, :1066, :1173-1190`

## Evidence
- Script header: "EXIT 5 / 6 'DEFERRED' (the normal result from an elevated shell) ... run the printed -StartApi command from a NON-elevated shell. The same code without that step means a real failure" (`upgrade-hasm.ps1:16-17`). `-Upgrade` and `-Rollback` REQUIRE an elevated shell (`:656` FAIL `start PowerShell as Administrator`, `:1066`), and the API start is refused from an elevated shell unless `-AllowElevatedApi` (`:949`, `:1040`, `:1173`). So on the owner's machine a successful `-Upgrade` ends with exit 5 by design, and the owner must then open a second, non-elevated PowerShell and run `-StartApi`.
- Owner document, quick start step 7 (`:23`) says only "use `...\upgrade-hasm.ps1 -PackageRoot ... -Preflight` first, then the same with `-Upgrade`"; it names neither the Administrator requirement nor the second shell. Section 6 and the checklist (`:212`) mention exit 5 `api-start-deferred` once ("then run the printed `-StartApi` from a NON-elevated shell").
- Section 11 item 4 (`:233`): "Failure after modification (exit 4 or 5): the databases may be partly migrated and the old API cannot read them; do not start the old API. Use `-Rollback -BackupDir <folder> -RestoreDatabases`". An owner who reads section 11 after seeing exit 5 will therefore roll back a healthy upgrade. Checklist item 13 and section 11 are in the same document and give opposite instructions for the same exit code. The script's own rule (the state file lists `api-start-deferred`) is not mentioned in section 11.
- The path is explicitly unproven: "NOT RUN: the elevated deferred-start flow" and "the elevated-shell path without `-AllowElevatedApi`" (`:94`, `:110`; run 16 repeats it, `WINDOWS-PREVIEW-RUN-16.md` section 3, bullet "NOT RUN: the elevated deferred-start flow"). The hosted rehearsal passes `-AllowElevatedApi`, so the owner's real flow is the one with the least evidence.
- `-StartApi` additionally needs a PostgreSQL administrator password again (`:1190`: `no PostgreSQL administrator password available (HASM_UPGRADE_PG_ADMIN_PASSWORD or an interactive prompt)`) and re-passes ten parameters (the printed command, `:103`, `:950-954`); this is what the owner is asked to run in an unfamiliar second window.
- `-StartApi` works only once, right after a deferral (`:1178`); it is not a restart tool (see F-413).

## Impact
The owner's actual upgrade ends in an exit code that section 11 classifies as failure; following it leads to an unnecessary rollback, while following the checklist leads to a second manual step that was never rehearsed. Combined with F-411 (setup also run elevated) owners cannot tell which window should be elevated for which command.

## Recommended action
1. Rewrite section 11 item 4: "exit 4 is a failure; exit 5 is a failure ONLY if `upgrade-state.json` does not list `api-start-deferred` (print the check as a one-liner: `Select-String api-start-deferred <BackupDir>\upgrade-state.json`)". Say the same in the quick start step 7 and in the run 16 page.
2. Add to step 7 a three-line recipe: window A (Administrator) `-Preflight`, `-Upgrade` (expect exit 0 or 5); window B (normal user, same Windows account) the printed `-StartApi` command; what success looks like.
3. Have the script print, on exit 5/6, a one-line plain statement "THIS IS NOT A FAILURE: files and databases are upgraded; open a normal PowerShell and run: ..." (the current text is in `Stop-Run` at `:1040`).
4. Rehearse the real flow: a hosted job that runs `-Upgrade` without `-AllowElevatedApi` (runner is an Administrator, so it will defer), then starts a non-elevated child via `Start-Process` with a restricted token or `runas /trustlevel:0x20000` and runs `-StartApi`. If infeasible, keep it in the NOT VERIFIED list and note the owner is the first tester.
5. Consider a single wrapper (F-416) that performs the two-step flow itself using `runas /trustlevel:0x20000` (de-elevated launch) so the owner never switches windows.

## Owner approval required
No for the documentation fixes and script message; no for the CI rehearsal job if it only adds a step to `windows-upgrade-rehearsal.yml` (not a protected file, but needs independent review); removing or weakening the elevation refusal (`Test-MayStartApi`) would be a security change and needs the owner.

## Confidence
High (both statements read verbatim).

## Proposed verification tests
- Doc consistency check in `tools/verify`-style static test (owner approval needed for that directory): section 11 must not classify exit 5 as unconditional failure.
- Hosted: upgrade rehearsal variant without `-AllowElevatedApi` asserting exit 5, state file step `api-start-deferred`, then `-StartApi` from a de-elevated process exit 0 and the post-upgrade verification passing.

## Duplicate check
Searched `OWNER-DECISION-PACKAGE-2026-12-05.md`, `INTEGRATION-STATUS.md`, `DECISIONS.md`, `ROADMAP.md`, `RESTART-HANDOFF.md` for "api-start-deferred", "-StartApi", "exit 5": no entry. The "NOT RUN" status of the elevated flow is recorded (`WINDOWS-PREVIEW-2026-12-05.md:110`) but not the contradiction in section 11. No F-xxx finding covers it.

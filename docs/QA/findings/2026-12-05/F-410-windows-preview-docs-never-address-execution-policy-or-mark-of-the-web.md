# F-410 Windows preview instructions never address PowerShell execution policy or Mark-of-the-Web; the first command fails on a default Windows 11

- **Finding ID:** F-410
- **Title:** The owner instructions run `.\setup-test-environment.ps1` / `.\upgrade-hasm.ps1` directly; no document, script header or package file mentions ExecutionPolicy, `Unblock-File` or Mark-of-the-Web (MOTW), and CI never exercises a restricted policy
- **Severity:** High (blocks the very first install step on a default machine; the owner hit it with Preview 16; no data or security impact)
- **Classification:** Confirmed defect (documentation / packaging gap). A previous independent review already flagged it as Low (L-8) and it was never closed.
- **Area:** Windows internal preview, installation friction
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0 (audit branch 7aba3b18ec1e95a5be2cc9775012788702b655e2)

## Affected components
- `docs/WINDOWS-PREVIEW-2026-12-05.md:20` (quick start step 4b), `:74` (section 5), `:63` (prerequisites), `:228-235` (section 11 "If something fails")
- `docs/WINDOWS-PREVIEW-RUN-16.md` (branch `origin/docs/windows-preview-16`, section 3a) defers entirely to the run 15 document
- `docs/WINDOWS-TEST-GUIDE.md:8-30` (the guide that is shipped inside the package)
- `.github/workflows/windows-test-package.yml:146-153` (what is packaged), `scripts/windows-preview/*.ps1` (unsigned, no header note)
- `.github/workflows/windows-test-smoke.yml:122-125`, `.github/workflows/windows-upgrade-rehearsal.yml:117-119` (CI invocation)

## Evidence
- Quick start step 4b: `open PowerShell as administrator in C:\HasmTest\artifact\scripts and run .\setup-test-environment.ps1 -PackageRoot ...` (`WINDOWS-PREVIEW-2026-12-05.md:20`). Step 7 and section 6 do the same for `upgrade-hasm.ps1`.
- `grep -rniE "ExecutionPolicy|Unblock-File|Zone.Identifier|Mark.of.the.Web" docs scripts .github` finds only (a) two CI lines that pass `-ExecutionPolicy Bypass` to `powershell.exe` and (b) one review record (`docs/review-records/pr-280-windows-test-package.md:51`): "L-8 | Low | guide section 3 | Windows 11 default execution policy (Restricted for Windows PowerShell 5.1) and Mark-of-the-Web on an extracted download will block `.\setup-test-environment.ps1`; not mentioned. | Add `Unblock-File` / `pwsh -ExecutionPolicy Bypass -File` (process scope only) note." The recommendation was never applied.
- The package is a browser download of a GitHub Actions artifact zip (`WINDOWS-PREVIEW-2026-12-05.md:9`), i.e. the zip carries a Zone.Identifier stream; Explorer "Extract All" propagates it to every extracted file, including the nested `HASM-Backend-win-x64.zip` and later `Hasm.Api.exe` / `Hasm.Admin.exe`. The hash check in section 3 (`:54-59`) does not clear it. The scripts are not signed (`windows-test-package.yml:149` only copies them; no signing step), so `AllSigned` and `RemoteSigned` + MOTW both refuse them. Windows 11 client default policy is `Restricted`, which refuses every `.ps1` regardless of MOTW. (Platform behaviour, not read from the repository; confidence high.)
- The scripts themselves are clean: `grep -n ExecutionPolicy scripts/windows-preview/*` has no hit, so nothing sets a machine policy. The setup script also dot-sources a second file (`setup-test-environment.ps1:64` `. (Join-Path $PSScriptRoot 'setup-helpers.ps1')`) and `upgrade-hasm.ps1` dot-sources `upgrade-helpers.ps1`; each file is checked separately by the policy, so unblocking only the file the owner types is not enough.
- CI invokes the scripts with `& powershell.exe -NoProfile -ExecutionPolicy Bypass -File ...` (`windows-test-smoke.yml:125`, `windows-upgrade-rehearsal.yml:119`) on a runner that has no MOTW, so every hosted "PASS" says nothing about the owner's real first step. `WINDOWS-PREVIEW-2026-12-05.md:5` correctly says a build is no evidence of an installation, but this particular failure mode is not listed among the NOT VERIFIED items (`:110`, `:126`).
- Run 16 page: "Everything not stated here (prerequisites, folder layout, install and upgrade steps ...) is unchanged: follow `docs/WINDOWS-PREVIEW-2026-12-05.md`" (`WINDOWS-PREVIEW-RUN-16.md:3`), so the gap carries into every later build.

## Impact
On a stock Windows 11 the owner's first command ends with "running scripts is disabled on this system" or "is not digitally signed". The obvious internet answer is `Set-ExecutionPolicy Unrestricted` (machine- or user-wide), which weakens a protection permanently. The document should give the safe, narrowly scoped commands. Possible secondary effect (suspected, medium confidence): MOTW on the extracted `Hasm.Api.exe` / `Hasm.Admin.exe` can also trigger Smart App Control / SmartScreen reputation blocks that `WINDOWS-PREVIEW-2026-12-05.md:235` then tells the owner only to "report".

## Recommended action
1. Add a short section "Run the scripts safely" (before step 4 in the quick start, and in the package guide):
   - Prefer to remove MOTW once, after the hash check: `Get-ChildItem C:\HasmTest -Recurse -File | Unblock-File` (or `Unblock-File` on the downloaded zip BEFORE extracting, so the nested zip and the executables are not marked either).
   - If the policy is still `Restricted`/`AllSigned`: run per process only: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\setup-test-environment.ps1 <params>` (or `Set-ExecutionPolicy -Scope Process -ExecutionPolicy RemoteSigned` in the open window). State explicitly: never `-Scope LocalMachine`, never `Unrestricted`; if Group Policy sets the policy (`Get-ExecutionPolicy -List` shows MachinePolicy/UserPolicy) the per-process switch is ignored and the owner must ask the administrator.
   - Print `Get-ExecutionPolicy -List` as the diagnostic command and the two error texts and their fix.
2. Ship a launcher in the package (see F-416) so the owner never has to type the policy switch.
3. Add a first-lines MOTW/policy note to the header of each packaged script.
4. Add a CI smoke step that copies the packaged scripts, adds a Zone.Identifier stream (`Set-Content -Stream Zone.Identifier`), and runs the launcher under `Restricted`/`RemoteSigned`, so the documented path is exercised. Add "execution policy / MOTW / SmartScreen on the extracted executables" to the NOT VERIFIED list until then.

## Owner approval required
No for the documentation, script header and a new launcher file (all under `docs/` and `scripts/windows-preview/`, none is a protected file). Yes, per `CLAUDE.md`, for the CI step because `.github/workflows/verification.yml` and `tools/verify/**` are protected; `windows-*.yml` are not on the protected list but a workflow change needs the normal independent review.

## Confidence
High (script and doc text verified; platform policy defaults from Microsoft documentation, matching the earlier review L-8).

## Proposed verification tests
- Doc/launcher test on a clean VM: download the artifact through a browser, extract with Explorer, run the documented commands under the stock policy; expected: setup starts without any machine-wide change; `Get-ExecutionPolicy -List` is identical before and after.
- CI: the Zone.Identifier + Restricted smoke step above; unit test that no script or launcher contains `Set-ExecutionPolicy` without `-Scope Process` (extend `tools/verify/check-qa.js` style static check, owner approval needed for that file).

## Duplicate check
Grepped `docs/OWNER-DECISION-PACKAGE-2026-12-05.md`, `INTEGRATION-STATUS.md`, `DECISIONS.md`, `ROADMAP.md`, `RESTART-HANDOFF.md` for "execution policy", "ExecutionPolicy", "Unblock", "Zone": no relevant hit (only unrelated "execution policy for #48"). `docs/QA/findings/2026-12-05/` has no F-3xx/F-4xx on this. Only prior mention: `docs/review-records/pr-280-windows-test-package.md:51` (L-8, Low, unresolved).

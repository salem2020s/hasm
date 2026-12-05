# F-411 Quick start tells the owner to run the setup from an Administrator shell; the setup script has no elevation check and then starts the API with that token

- **Finding ID:** F-411
- **Title:** Documented setup path contradicts the project's own rule "the API must not run with an Administrator token"
- **Severity:** Medium
- **Classification:** Confirmed defect (documentation vs script contradiction; missing guard)
- **Area:** Windows internal preview, installation friction and least privilege
- **Source commit:** 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0 (audit branch 7aba3b18ec1e95a5be2cc9775012788702b655e2)

## Affected components
- `docs/WINDOWS-PREVIEW-2026-12-05.md:20` (step 4b), `:63` (prerequisites: "Administrator rights for the installer and scripts"), `:7-26`
- `scripts/windows-preview/setup-test-environment.ps1:107-113` (ACL work), `:259-262` (`Import-Certificate ... Cert:\CurrentUser\Root`), `:207` (DPAPI), `:287-290` (API start); no elevation test anywhere in the file
- `scripts/windows-preview/upgrade-hasm.ps1:19-20`, `:949`, `:1040`, `:1173` (the opposite rule)

## Evidence
- Quick start: "open PowerShell as administrator in `C:\HasmTest\artifact\scripts` and run `.\setup-test-environment.ps1 ...`" (`WINDOWS-PREVIEW-2026-12-05.md:20`).
- The upgrade helper states the policy: "The API must not run with an Administrator token (the original setup started it unelevated)" (`upgrade-hasm.ps1:19`), enforces it with `function Test-MayStartApi { return ((-not (Test-Elevated)) -or [bool]$AllowElevatedApi) }` (`:949`) and refuses to start the API from an elevated shell (`:1040`, `:1173`).
- `grep -n -i "elevat" scripts/windows-preview/setup-test-environment.ps1 setup-helpers.ps1` finds only prose about "administrator" the application login: no `Test-Elevated`, no refusal, no warning. Line 287-290 starts `Hasm.Api.exe` via `cmd.exe` as a child of the current (elevated) token.
- Nothing in the setup needs elevation: `Protect-Directory` runs `icacls` on the user's own `%LOCALAPPDATA%\HasmTest` (`:33`, `:103-115`), `Import-Certificate` targets `CurrentUser\Root` (`:261`), the credential is DPAPI current-user (`:207`), PostgreSQL and `Hasm.Admin` run as ordinary child processes.
- Account mix-up risk: if the owner is a standard user and elevates with a different administrator account (credential prompt), `$env:LOCALAPPDATA`, the DPAPI credential file and the `CurrentUser\Root` test CA all belong to the ADMIN account, not to the Windows account that later runs the desktop app. The app then sees an untrusted certificate and `-StartBackendOnly` from the normal account cannot decrypt `runtime-db.cred` (`:268`).

## Impact
The preview's own security statement is violated by the official instructions: the network-facing API (listening on 7241) runs elevated, and its data directories are ACL-protected for the elevated identity only. The owner can also end up with the CA trusted in the wrong account (symptom: certificate error in the app), which looks like an installation failure. The same shell elevation is what makes `upgrade-hasm.ps1 -Upgrade` exit 5 (see F-415), so owners are routinely walked into the least-tested path.

## Recommended action
1. Change step 4b and section 4/5 to "open a NORMAL (non-elevated) PowerShell as the Windows user who will use the app"; keep elevation only for the desktop installer (if it is per-machine) and for `upgrade-hasm.ps1 -Upgrade/-Rollback`, and say so per step.
2. In `setup-test-environment.ps1` add a guard: refuse (or warn and require a new `-AllowElevatedApi`-style switch) when `Test-Elevated`; refuse when `$env:USERNAME` of the elevated token differs from the interactive user (`explorer.exe` owner) to avoid the wrong-account store.
3. Re-use `Test-Elevated` from `upgrade-helpers.ps1` rather than a second implementation.

## Owner approval required
No (script and documentation under `scripts/windows-preview/` and `docs/`; not a protected file; it strengthens an existing stated rule). Confirm only that nothing in the installer needs the elevated shell (the NSIS installer itself is a separate step).

## Confidence
High for the contradiction and the missing guard; medium for the "different admin account" scenario (depends on the owner's machine).

## Proposed verification tests
- `test-setup-helpers.ps1`: unit test of the new guard (mock `Test-Elevated` true => refusal exit, false => proceed).
- Hosted smoke: assert the API process token is not elevated after setup (runner is an Administrator, so this needs `-AllowElevatedApi` equivalent plus a negative test that the default refuses).

## Duplicate check
`grep -in "elevat"` over `OWNER-DECISION-PACKAGE-2026-12-05.md`, `INTEGRATION-STATUS.md`, `DECISIONS.md`, `ROADMAP.md`, `RESTART-HANDOFF.md`: no entry about the setup path; the elevated-shell upgrade flow is documented as NOT RUN in `WINDOWS-PREVIEW-2026-12-05.md:110` but the setup script's own elevated use is not mentioned. No F-xxx finding covers it (F-200 is about service-account ACLs).

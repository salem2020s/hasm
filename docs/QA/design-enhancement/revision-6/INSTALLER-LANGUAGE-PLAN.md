# Revision 6: installer language-resource selection, assessment and plan

Status: read-only assessment plus a proposed slice. No installer code, workflow or protected file is changed. The Revision 6 text (README, Master-review, section "Installer flow and deployment") is reference data; it is a design concept, not approved scope: owner decisions on "installer and preference compatibility" are listed there as open. Statements marked (verify) come from general knowledge of Tauri 2 and NSIS and were NOT checked against a built installer; no installer artifact was built or inspected for this assessment. German is NOT offered in the Windows preview.

## 1. What exists today (read from the repository)
- `src/desktop/src-tauri/tauri.conf.json`: `bundle.targets = ["nsis"]`, no `bundle.windows.nsis` block, so no language list, no language selector and no custom installer resources are configured; window title is bilingual ("HASM — حسم"); CSP restricts connectivity.
- The packaged preview (`.github/workflows/desktop-package.yml`, `windows-test-package.yml`, `scripts/windows-preview/*.ps1`) builds an UNSIGNED internal NSIS installer with `npx tauri build --bundles nsis --config <temp json>`; setup of backend, PostgreSQL and certificates is a separate manual PowerShell helper (`setup-test-environment.ps1`), not a wizard. `docs/WINDOWS-TEST-PACKAGE-NOTES.md` states: no guided installer, no Phase 4.5 deployment, no signing, no update channel.
- Backend tools: `Hasm.Admin postgres-preflight --lang` accepts en and ar only (Revision 6 evidence). The app language default in the installed client comes from the provider (Arabic) and the per-user preference; the installer does not seed it.
- Protected (owner's explicit instruction needed): `.github/workflows/**` (including `desktop-package.yml` and `windows-test-package.yml`) and `tools/verify/**`. Not on the protected list: `src/desktop/src-tauri/tauri.conf.json` and `scripts/windows-preview/prepare-build.ps1`, although the preview build reads the override that `prepare-build.ps1` writes.

## 2. What the concept requires (Revision 6)
1. One language step after bootstrap and before company setup: select deployment model, installer display language, application languages (English locked on, Arabic core), initial application default (an eligible one; replacement required if the default is deselected).
2. Installer display language selects only the wizard/bootstrap resources; installation-wide enabled list defines eligibility; the initial default is a separate value seeded for first sign-in (standalone and server use the same validated profile).
3. Native names, required/core/optional status and measured sizes ("size unavailable" until measured); keyboard order, visible focus and announcements; shared tokens only; offline readiness; recovery copy works without central resources; preferences preserved on upgrade.

## 3. NSIS capability (verify)
- Tauri's NSIS bundler exposes `bundle.windows.nsis.languages`, `displayLanguageSelector` and `customLanguageFiles` (verify against the pinned Tauri version). With several languages and the selector on, NSIS shows its own language dialog and picks the wizard text from the chosen language file. English and Arabic wizard strings are available as stock NSIS language files; German is stock too (verify exact file names and that Arabic is in Tauri's supported list).
- NSIS is a fixed wizard: it cannot show a custom multi-select of application languages, sizes, native-name groups, or per-option keyboard descriptions. Arabic: NSIS applies right-to-left layout for languages flagged RTL in the language file (verify it works with Tauri's template pages and with 960x600-class dialogs); mixed Arabic/Latin text (product name, paths) needs visual inspection.
- The wizard cannot satisfy the full concept (application-language list, default, sizes); that needs either a custom NSIS page (installer architecture change) or a first-run step in the application.

## 4. Feasible without touching protected files or installer architecture
- A. Wizard display language only: add a `bundle.windows.nsis` block (English plus Arabic, selector on) to `tauri.conf.json`. This file is not on the protected list, but the packaged-preview build uses an overridden config (`tauri-preview.json`) written by `scripts/windows-preview/prepare-build.ps1`, so the change may not reach the preview build and must be confirmed against that script (the workflow itself is protected).
- B. Application languages and initial default as a first-run step in the shared frontend (before sign-in, shown once), built on the registry now on main (PR 505): native names, locked English, Arabic core, default selection, stored through the existing device key `hasm.locale`; no installer change, same on Web and Tauri. The server contract (ar|en only) stays unchanged; a German choice remains device-local and unbundled.
- C. Seeding by the setup helper (`HASM_SETUP_*` option for the initial default) is a script change that needs the Phase 4.5 owners; defer.

## 5. Recommended small slice (when the owner approves the installer concept)
1. Slice I-1 (docs and tests only, safe now): record which installer strings exist, which languages the pinned NSIS supports (checked on a hosted runner build, evidence by SHA), and an Arabic wizard screenshot at 960x600 (the Revision 6 prototype image `Evidence/installer-ar-960x600.png` is synthetic and not evidence).
2. Slice I-2: first-run language step (B) with AR RTL and EN LTR tests, keyboard and focus tests, screenshots at 1920x1080, 1366x768, 960x600; no German option while `de` is unbundled.
3. Slice I-3: wizard language list (A), after the preview-build path is confirmed; unsigned internal only.
4. Later (Phase 4.5): custom NSIS page or service-level seeding, signing of installer resources, size measurement per target, upgrade preservation of preferences, Linux terminal route.

## 6. Risks
- Arabic RTL in the NSIS wizard: mirrored page flow, bidi of product name and paths, truncated buttons, untested with Tauri's template (verify); an RTL defect appears only on a real Windows run, not in this repository's CI.
- Installer text language and application language can disagree (wizard Arabic, app English); the concept keeps them independent, so copy must not imply otherwise.
- Offering an unreviewed German wizard or app language would contradict the review gates (`BUNDLING-SLICE-PLAN.md`).
- Signing: changing installer resources later changes the signed payload; plan with the update and signing work.

## 7. Position
German is excluded from today's Windows preview and from any installer language list until `de` is bundled under `BUNDLING-SLICE-PLAN.md`. Native Windows, real installer behaviour and measured sizes: NOT VERIFIED.

# HASM Windows internal PREVIEW, refreshed build (run 16), 2026-12-05

**INTERNAL, UNSIGNED PREVIEW for owner testing. NOT the official 1.0 release, NOT Phase 4.5, not for production data.** This page refreshes `docs/WINDOWS-PREVIEW-2026-12-05.md` (run 15, commit `fe1f7e2771f85faf2ba5e7912f285c664591c497`, which stays the FALLBACK build). Everything not stated here (prerequisites, folder layout, install and upgrade steps, rollback, acceptance checklist, failure handling, known limitations, honest NOT VERIFIED items) is unchanged: follow `docs/WINDOWS-PREVIEW-2026-12-05.md`, replacing the version `0.0.0-internal.15` by `0.0.0-internal.16` and the installer file name by the one below. **A successful build is not evidence of a successful installation on a clean Windows 11 machine.**

## 1. Build identity

| Item | Value |
|---|---|
| Source commit (full SHA) | `3dfb0f15bc244dc202b387bff3e3d8ab585c56a0` (tip of `main` after PR 524) |
| Workflow run URL | `https://github.com/salem2020s/hasm/actions/runs/47537600763` |
| Build date (UTC) | `<BUILD-DATE: fill in>` |
| Internal preview version | `0.0.0-internal.16` |
| Installer file name | `HASM-Preview-UNSIGNED-INTERNAL-TEST-BUILD_0.0.0-internal.16_3dfb0f1_x64-setup.exe` (pattern of run 15; confirm in the run) |
| Installer SHA-256 | `<INSTALLER-SHA256: fill in>` |
| Backend zip SHA-256 | `<BACKEND-ZIP-SHA256: fill in>` |
| Package artifact | `HASM-WindowsTestPackage-UNSIGNED-INTERNAL_3dfb0f15bc244dc202b387bff3e3d8ab585c56a0`, `<ARTIFACT-SIZE: fill in>` bytes, expires `<ARTIFACT-EXPIRY: fill in>` (7 days; the `wtp-backend-...` and `wtp-desktop-...` entries are build intermediates, do not use them) |
| Download | GitHub Actions > Windows test package > run 16 > Artifacts (signed in to GitHub with repository access) |
| Signed | No (Authenticode `NotSigned`; SmartScreen will warn) |

## 2. What is new compared with run 15 (merged pull requests only)

Source: GitHub REST compare `fe1f7e27...3dfb0f15` (77 commits) and `pulls/<n>.merged` checked for each number on 2026-12-05. Merged between the two builds: **#515, #518, #520, #521, #522, #523, #524**. No other pull request is in the delta.

* **#515 Phase 3.8C S1a, shared tracking-flag rule of the item writers (D-427), BACKEND, ACTIVE (not inert).** One rule (`Hasm.Infrastructure/Inventory/TrackingFlagRules.cs`) is used by item create, item update and the items import. It refuses: a serial item whose base unit allows decimals; switching a lot, serial or expiry flag ON while the item holds stock, sits on an open (draft or submitted) stock document or stocktake, sits on an approved stocktake without a generated adjustment, or has the negative-stock eligibility flag set. Switching a flag OFF stays allowed. Four new refusal codes have Arabic and English texts. Reachable wherever items are edited or imported, for users who already hold the item update permission; existing items are not changed. Tracked items remain unsupported for stock posting (`tracked_item_not_supported_yet` is untouched). New read-only endpoint `GET /api/v1/company/inventory/items/tracked-with-stock` (permission `company.items.view`): endpoint only, NO screen. **No migration, no schema change, no permission** (verified: the tree of the frozen commit still ends at company `0053_company_revenue_recognition_record.sql` and system `0044_personal_note.sql`). Limit stated by the PR: raw SQL bypasses the rule until a later database-trigger slice. The only backend file of the Api and Admin projects that changed since run 15 is `Hasm.Api/Company/InventoryEndpoints.cs` (that endpoint); no change under `scripts/windows-preview/**` or the Windows workflows.
* **#518 and #524 (R5-3b second and third batch), frontend only, reachable:** the contextual Refresh command of the Command Palette is bound to the Journal, Stock documents and Commercial documents lists (#518) and to Branches, Warehouses, Inventory groups and Inventory items (#524). **#520:** a test only (Refresh is withdrawn while the cash voucher and cash transfer editors are open).
* **#522 Revision 6 pilot stack, frontend only:** `contentLanguageOf` (data names and export language no longer assume the interface language is Arabic or English), `formatLocaleOf`, an UNBUNDLED German pilot catalog (not part of the runtime catalog), registry-driven language QA tests and an inert German hyphenation rule. `de` stays `bundled: false` in the language registry: **no German interface exists in this preview**, no German review is claimed, and Arabic and English output is unchanged (the PR states byte-identical tested output).
* **#523 `Field` moved into `packages/ui` (D-435), frontend only:** behaviour-preserving refactor; no visible change intended.
* **#521:** documentation (the run 15 preview document).

Activation summary: UI-only changes (#518, #520, #523, #524, #522) are reachable under the unchanged permissions; #515 is the only behaviour change visible to a user of the item screens and the items import (new refusals); nothing is behind a flag; nothing in the delta enables COGS clearing (`ClearingEnabled` unchanged and false, `Hasm.Api/Company/InventoryAccountingEndpoints.cs`), and the permission gaps of section 8.2 of the run 15 document (purchasing, cash vouchers and transfers, flow mode, commercial accounting, reconciliation, stock export) are unchanged.

## 3. Hosted evidence for this build

* Package run 47537600763: `<PACKAGE-RESULT: fill in>` (jobs backend-package, desktop-package including the installer silent install and launch, assemble).
* Hosted smoke including the installer smoke: `<SMOKE-RUN-URL: fill in or state NOT RUN>`; result `<SMOKE-RESULT: fill in PASS and NOT VERIFIED lines>`.
* Hosted upgrade rehearsal, OLD = package run 13 (run 46500916061), NEW = run 47537600763: `<REHEARSAL-RUN-URL: fill in or state NOT RUN>`; result `<REHEARSAL-RESULT: fill in PASS and NOT RUN lines>`.
* Limits stay as in sections 6a and 6b of the run 15 document: hosted runner, not a clean Windows 11; the elevated deferred-start flow, PostgreSQL 18.6 with TLS, desktop page content and server-data preservation by the installer are NOT VERIFIED; the upgrade seed has no stock, party, cash or commercial rows.

## 4. Which build to use

Use run 16 (this page) for the newest code. If anything fails that is not caused by your environment, report it and fall back to run 15 (`docs/WINDOWS-PREVIEW-2026-12-05.md`, artifact expires 2026-12-12T13:56:34Z). Database upgrades to either build use the same migrations (company 0053, system 0044), so a database upgraded by run 15 is also readable by run 16 and the reverse.

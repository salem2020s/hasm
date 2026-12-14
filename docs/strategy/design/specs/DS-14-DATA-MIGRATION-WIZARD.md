# DS-14 Data migration wizard (File > Migrate, read-only pilot scope)

Label: APPROVED DIRECTION (Revision 5 workstream C, owner 2026-12-03/04; D-390, D-392) + `docs/DATA-MIGRATION-WIZARD-DESIGN-PILOT.md` (design proposal, itself not independently reviewed); NEEDS FIDELITY REVIEW against the Revision 5 lab (`revision-6/Lab`, `HASM-Revision-5.zip` Lab): not opened in this run. Task: T-UI-007 M11 (2 units). Source of truth for steps, persistence boundary and permissions is the pilot document; this spec adds only layout/behaviour.

## 1. Scope guard (binding)
Pilot is READ-ONLY and stateless (option P1: new read-only analysis endpoint; default until approval: pilot NOT built, capability flag off, File > Migrate disabled and unlisted from command search, tracker R5-C5). No Submit/Approve/Apply/Cutover control exists in any state; terminal states are Analysed, Refused (reason code), Expired. Financial categories are listed as "not available in this pilot". Owner topics T6/T8 are OPEN: Trial/licence behaviour is not decided here.

## 2. Layout
Full-page wizard under Data Import Center context, `bounded` width; stepper (not `Tabs`: steps are sequential) with five steps from the pilot document: 1 Source selection, 2 Read-only analysis, 3 Mapping preview, 4 Validation report, 5 Dry-run summary (zero writes). A persistent banner: company and cutover context + "Analysis only: nothing was or can be imported". Moving between steps never saves, discards or resets input; Back/Next + Cancel stay visible; leaving with unsaved mapping uses the unsaved guard.
Step regions: 1 category `Combobox` M + file chooser + format notes (CSV/XLSX neutral names); 2 analysis facts table (file kind/size, SHA-256, sheets, header row, columns, rows, encoding/delimiter, per-column inferred type, null/duplicate counts, format fingerprint) + results `DataTable`; 3 mapping table (source column -> target field, required/optional, transform preview before/after for dates, numbers, decimals shown as strings, duplicate-target highlight) using saved templates; 4 outcome counts (error/warning/conflict/exact match) with row address + code table and dependency report (which categories must exist first); 5 summary counts and control totals; Export report only (no import action).

## 3. States
Disabled capability (gated panel with reason), upload over limits (bounded reader refusal codes), unsupported format, expired analysis, permission denied (`company.imports.view` + `upload` + adapter permissions: absence shows no existence hint), audit/session expiry mid-wizard.

## 4. Acceptance
No decimal passes through binary floats in preview; AR/EN identical steps; keyboard stepper (Tab/Enter, no hidden shortcuts); screenshots of each step at three sizes in both locales; test that the DOM contains no apply/approve control at any step; localized neutral terminology per R6 terminology list.
Traceability: Revision 5 R5-S6 (P2, OWNER), R5-C2 PR 477; SRS 14.1, 14.2, 15; Phase 3.27 remains unimplemented (financial migration NOT in scope).

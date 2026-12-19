# SP-1..SP-3 minimal design (Cloud, task T-UI-009 part 1)

Status: design of the Cloud-owned shared-package prerequisites named in `README.md` ("Cloud-owned shared-package prerequisites"). Baseline `origin/main` e1da17897. No new dependency, no CSS, no visual change.

## SP-1 View-id registration (`packages/ui/src/ViewPreferences.tsx`)
`VIEW_FILTER_IDS` / `VIEW_COLUMN_IDS` gain the ids below in ONE commit. `ServerPreferenceStore.ts` already derives its mappings from both arrays, so no mapping edit is needed; ids match the server `ScreenPattern` (`^[a-z][a-z0-9._-]{0,63}$`, `UserPreferenceRegistry.cs`). Sign-out clearing (`VIEW_PREFERENCE_KEYS`) follows automatically. A screen that does not use `ColumnChooser` or a persisted filter simply never writes its key.

| Task | Ids (each registered as filter id and column id) |
|---|---|
| T-UI-002 reports (DS-01 registry) | `report.branch-summary`, `report.tax`, `report.ageing`, `report.receivable-statement`, `report.cheque-register`, `report.aggregation-tb`, `report.document-movement`, `report.daily`, `report.bank-rec`, `report.tracking`, `report.numbering`, `report.document-flow`, `report.commercial-recon`, `report.interbranch` |
| T-UI-003 designers | `designer.report-library`, `designer.print-library` |
| T-UI-004 | `bankrec.sessions`, `bankrec.lines`, `recurring.runs` |
| T-UI-005 | `purchase.documents`, `sales.documents` |
| T-UI-006 | `cheques`, `receivables`, `notifications.security` |
| T-UI-007 | `licence.seats`, `update.history` |

Stock valuation reuses the existing `stock.balances`. A test pins uniqueness, the server pattern and that every id maps to a server preference slot.

## SP-2 Wizard dialog extraction
`ImportWizard`, `ImportStage` and the `ImportStep` list move from `pages/Imports.tsx` to `apps/web/src/wizardDialog.tsx` as `WizardDialog` / `WizardStage` with unchanged markup, class names (`.import-wizard*`, `.import-stage`, `.import-steps`) and data-testids. The only change is that `steps`, the step-label key resolver (`imp.step.<id>`) and the dialog aria-label become props, defaulting nowhere: Imports passes its own seven steps and keys, so its DOM and catalog keys are byte-identical. New wizards (migration, installer) pass their own steps and keys. The position text keeps the existing key `imp.stage.position` unless a `positionKey` prop is given. CSS is not touched (class names kept, tokens unchanged); the existing Imports tests are the regression proof and a new test covers a second step list in AR and EN.

## SP-3 Shared registration (`apps/web/src/screenRegistry.tsx`)
One Cloud-owned module holds `REGISTERED_SCREENS: readonly RegisteredScreen[]` (empty today, entries added by Cloud from a Local hand-over). An entry: `path`, one access rule (`permission | anyOf | anyScope | centralAdmin`), `width`, lazy `element`, `labelKey`, `menu` group (`company | accounting | inventory | commercial`), `commandOrder` (>= 1000, unique) and optional `launcher: { reportId }`. Pure derivations, each unit-tested with sample entries and AR/EN catalogs:
- `registeredRoutes()` appended to `ROUTES` in `App.tsx` (the route gate is unchanged and still pinned).
- `registeredMenuItems(group, auth)` appended to each menu group in `App.tsx`, filtered with the same access rule as the route gate.
- `registeredCommands()` appended to `NAVIGATION_COMMANDS` (`go.<slug>`, menu `go`, the entry's access and path); built through `createCommandRegistry`, so label keys must exist in both catalogs.
- `registeredLauncherMap()` merged into the `SCREEN` map of `ReportCenter.tsx`.
A validator (run at module load and in tests) rejects duplicate or clashing paths, duplicate command orders, a path outside `/company|/accounting|/inventory|/commercial|/reports`, a missing label key in either catalog, and an entry without exactly one access rule. Shell tool-column regions are not registered here: PP-9b states that a business screen never registers into it, so no region API is added.

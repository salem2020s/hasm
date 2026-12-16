# LB-MASTER-03 Cloud wiring notes

Branch claude/m3-wiring. Everything is read-only and fail-closed; no D-214 or D-569 gate, permission code, preset, migration or scan test was touched.

## 1. Report catalog families
Registered in `ReportDefinitionCatalog.Families`: `stock` (stock-valuation; real codes `company.stockbalance.view` and `company.stockbalance.export`, passes the lint).

NOT registered (each fails the existing lint, nothing invented, lint untouched). OWNER DECISION NEEDED (permission codes):
| list | lint result | decision needed |
|---|---|---|
| receivables-ageing, payables-ageing | `export_permission_unknown` | a receivables export permission code, or an explicit view-only definition rule in the lint |
| receivables/payables statement | not listable (route answers 501 until a source is registered) | source registration |
| receivables/payables open items | not listable (no route) | route |
| cheque-register | `export_permission_unknown` | a cheque export code (route exports today with the view code plus the shared ExportGate) |
| aggregation-trial-balance | `view_permission_unknown`, `export_permission_unknown` | view and export authority (DP-01) |
Consequence: discovery (`/reports/discovery`) still lists the receivables and cheque reports (it carries them in `ReportDiscoveryService.Entries`, independent of the catalog), with `canExport=false`.

## 2. Discovery
`GET /api/v1/company/reports/discovery` (new, only route added), DI `ReportDiscoveryService` in `LedgerSetup`. Auth: `RequireAuthorization` plus `AccessEndpoints.ResolveActor` (company from the session), `no-store`, empty list without a grant, like `/reports/definitions`.
Low L-1 decision: discovery requires an EXERCISABLE grant (company-wide, or a grant whose scope kind the code's resource can exercise: `EffectivePermissions.Has` on the grant's own target). Inert grants (warehouse grant of a branch-level code and the reverse) no longer list a report. This is stricter than the sibling "held anywhere" gates but only hides, never exposes. The sibling gates themselves are unchanged (decision for the owner whether they should require an exercisable target too).
Matrix: `EndpointReadPermissionMatrixTests.OpenToAnyMember` gained `GET /api/v1/company/reports/discovery` (same reason as `/reports/definitions`: empty list without a grant). That test class is PostgreSQL integration; no count in it is pinned by a number (the exemption set is checked by `Except(gets)`). No PG class or fact was added.

## 3. Cheque print source
`ExtendedPrintDocumentTypes.Cheque = "cheque"`; `ChequePrintSource` registered as `IExtendedPrintSource` in `PrintSourcesSetup.AddHasmPrintSources` (this is where the extended sources are registered; `PrintSetup.cs` is unchanged). It prints through the existing print route only for a template of type `cheque`; no standard template was added (`StandardPrintTemplates.Types` stays 6, pinned). `IsFinal` stays false. Review L-3 comment fixed. OWNER DECISIONS still open: what a final cheque print is; barcode charset for cheque numbers; whether a standard cheque template is wanted.

## 4. Print preview
Review L-4 fixed: `preview_roll_too_long` is returned when a continuous page plus the two mark strips would exceed `PrintPageGeometry.MaxContinuousHeight` (unit test). No endpoint exposed: the contract (who may preview, which dictionary and sample data, rate limits, route permission) is a decision needed.

## 5. N-1 licence snapshot
`LicenceStatusProjection.ToAlertSnapshot(LicenceStatusView)` added inside the already allow-listed `Licensing/Gate/LicenceStatusProjection.cs` (pure mapping, codes only, no parameters). `CountedActionGateTests`, `EntitlementVerifierTests` and the LogRedactor scan pass unchanged before (reviewed head) and after (this branch; 250 licence-related tests green). Because the scans forbid any name of the gate layer outside Licensing, the CALLER of the adapter must also live in Licensing (or the scans must be extended in a separately reviewed change); that caller is the status-endpoint slice, not done here.

## Review note L-4 (information)
Registering the cheque dictionary means template Check, Preview and Publish now accept templates of type `cheque` (before: `document_type_not_registered`). They still need the existing Design/Publish permissions; printing stops at `print_document_not_final` before any seal or audit.

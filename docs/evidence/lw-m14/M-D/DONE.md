# M-D DONE: print sources II (commercial document, label resolver, standard templates)

## Statuses
- IMPLEMENTED: yes (counts below).
- WIRED: not wired.
- OPERATIONAL: no (not claimed by Local).

## Delivered
- `PrintTemplates/CommercialSources/`: `CommercialDocumentPrintSource`, `PermissionAwarePrintLabelResolver`, `StandardPrintTemplates` (36 templates: 6 types x 3 papers x 2 languages).
- `Hasm.Api/Company/PrintStandardTemplateEndpoints.cs`: `MapPrintStandardTemplateEndpoints()` (2 GET routes, permission `company.printtemplates.design`) and `AddHasmCommercialPrintSource()` (the helper lives here because the Infrastructure directory has no ASP.NET service-collection dependency; same allowed-path set).
- Contract `docs/api-contracts/print-sources-commercial.md`.

## Tests (executed, seen)
- Unit `StandardPrintTemplatesTests`: 40/40 passed (every template validates against its dictionary, lays out without engine failure, renders a deterministic `%PDF`, in both languages and three paper kinds; RTL/Arabic checks; unknown values null).
- PostgreSQL (real host, real sessions): `CommercialPrintSourceTests` 5/5 and `StandardTemplateEndpointTests` 2/2 executed, passed, 0 failed, 0 skipped (`--expect` given): ids only without master-data permission; names with permission+scope; scope excluding branch/warehouse falls back to id; hostile ids (empty, random, no user, foreign company) print the id; draft 409, approved prints `%PDF`, other-branch user 404, no print permission 403, no session 401; catalogue 401/403/200 with 36 items, nothing created, 404/400/405 cases; a standard template saved through the real create/publish routes prints a real approved supplier invoice.
- Helper change in my own test support: `GrantAsync` now also fills `WarehouseScopeEpoch` for warehouse-scope grants (affects only new warehouse grants).

## Decisions / notes (D-048)
- Inactive master-data records print the id (as the brief states); label is `CODE - name`.
- The label resolver is shared with M-C sources; cash account ids print as ids (the resolver resolves GL accounts only).
- Typography choices (label text, column sets, numeric alignment) are defaults.

## ACTIVATION BOUNDARY
Permissions used now: `company.printtemplates.print` + the document's own view permission and scope (print); `company.printtemplates.design` (standard template catalogue); master-data view permissions for names. TEMPORARY fail-closed boundary, not a permanent authorization.
Proposed for review: optional print code per family (see M-C); no new code needed for the catalogue (design is the right level). Routes stay unmapped until Cloud wires them; the commercial source is inert until `AddHasmCommercialPrintSource()` is called.
Security review flag: the label resolver (N-326-10) decided default recorded above.

## NOT VERIFIED
Visual PDF quality by a human; behaviour in a company with the production registry only (purchase_order) beyond what the test composition covers.

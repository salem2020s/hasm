# LW-M14 CLOUD-REQUESTS (consolidated; one section per milestone)

All routes are functions only until Cloud wires them. The existing view/export/print permission used by Local in each milestone is a TEMPORARY FAIL-CLOSED boundary and NOT a permanent authorization of the new function.

## M-A document movement report
- Wiring: `builder.Services.AddHasmDocumentMovementReport();` / `app.MapDocumentMovementEndpoints();`
- ACTIVATION BOUNDARY: uses `company.commercialdocs.view` + (`company.purchasing.view` | `company.sales.view`) per branch for read and export. Proposed new code: `company.documentreports.export` (document reports, not privileged, branch scope; separates download of complete datasets from viewing). Routes stay unmapped until decided.
- Endpoint matrix rows and PG registry: see ENDPOINT-MATRIX-REQUEST.md / PG-REGISTRY-REQUEST.md (written in M-J).

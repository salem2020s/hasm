# Implementation checklist

Production implementation requires separate owner authorization. Review the [architecture](specification/DESIGN-AND-ARCHITECTURE.md), [acceptance criteria](specification/ACCEPTANCE.md) and [command workbook](HASM-R5-Command-and-Import-Mapping.xlsx) before selecting authorized slices.

| Workstream | Slice | Status and dependency |
|---|---|---|
| A | Global menus and Compact Hybrid | Proposed. Reuse shared primitives and bilingual catalogs. Pilot navigation and View first. |
| A | Shared command registry and contextual actions | Proposed. Bind to existing controllers and permission checks. Coordinate toolbar adoption with R4-5. |
| A | Quick Access Toolbar, keyboard shortcuts, Command Palette | Proposed. Requires command bindings. Use registered per-user preferences and verify shortcut conflicts and focus behavior. |
| A | Workspace management | Proposed. Build on route, active context and unsaved guards. Existing production tabs are scoped to individual forms. |
| B | Existing import UI improvements and Data Import Center | Existing import operations and templates. Proposed consolidated center and safe deep links. Start independently of shell policy. |
| B | Routine Import Wizard, field mapping and reusable templates | Existing processing and templates. Proposed guided UI using current APIs and independent approval. |
| B | Data Migration Wizard, validation and reconciliation | Synthetic proposal. Real financial execution requires approved Phase 3.27 scopes, staged execution, reconciled totals and recovery. |
| B | Future import adapters | Deferred pending reviewed scope and policy. Preserve company, fiscal, currency, document and inventory controls. |

Begin each PR from current main, recheck overlapping work, and retain the existing CI and independent review requirements. Workstream A has no dependency on Workstream B. Workstream B can pilot routine imports against the current shell.

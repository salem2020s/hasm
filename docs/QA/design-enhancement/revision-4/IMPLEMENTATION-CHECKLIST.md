# Classified recommendations and implementation checklist

Classifications describe the reconciled source at a345d666. Recheck each item against current main and active implementation PRs. Record the current symbol, commit or test proving completion before assigning work. The priorities below apply to the remaining delta. Where an item contains a foundation and an extension, its row names the extension explicitly.

| Priority | Classification | Recommendation and completion check |
|---|---|---|
| Preserve | Already implemented in production | Journal Option A, status chip, shared DataTable, exact currency metrics and sticky actions above the Calculator. Keep them through header changes. |
| Preserve | Already implemented in production | Shared Tabs already supplies the tablist/panel relationships, mounted hidden/inert panels, mirrored keyboard navigation, selected underline, error and dirty indicators. Reuse it for content tabs. |
| Preserve | Already implemented in production | Pagination, usePagination, useLatestRequest, requireTotal and server totals on six lists. Retain the shipped 25/50/100/200 choices, default 50, current query limits and sorting contracts. |
| Preserve | Already implemented in production | WorkspaceFrame, docked/floating Calculator, Information Panel, Learning slot, four per-user learning keys, opt-in journal guide and control-boundary token. Preserve existing explicit choices and lifecycle. |
| P1 | New implementation required | Give Field semantic XS/S/M/L/XL/Fluid roles with min/preferred/max and a wrapping layout contract. Pilot the journal date, branch and description. Apply the same roles to eligible master forms and keep full values editable. |
| P1 | New implementation required | Move sealed commercial net, tax and gross into a common editor summary visible from Lines. Preserve server values, signs, precision, currency and formatting. Retain seal metadata in its current section. |
| P1 | Partially implemented | Tabs indicate errors and preserve drafts. Add field-key-to-section resolution and accessible summary links; reveal/focus each invalid field while preserving identity, revision and complete-command Save. |
| P2 | Partially implemented | Extend existing guided Locate to present an authorized content tab before focusing its registered target. Reuse document-scoped events, pause/resume and the existing permission checks. |
| P2 | Partially implemented | Build the shared list toolbar around current filter, column and paging primitives. Standardize bounded search, Clear, reset-to-first-page, result announcements and retained context. Render Create, sort and Export only when the workflow supports them. |
| P2 | Partially implemented | Existing overflow scrolling and active selection cover many widths. Recheck selected bounds after resize, direction, label, badge or text-size changes; wrap overly long individual labels within the strip. |
| P2 | Partially implemented | Apply the workbook per screen. Rows marked Retain are preservation work where present. Rows marked Merge into header require a screen-specific check of required fields and command boundaries before changing placement. Preserve separate proposals, saves and revisions on party and company records. |
| P3 | Requires owner decision | Optional three-way density preference, new-user Standard default and legacy compact migration semantics. Keep current rendered spacing until migration policy is resolved. Width corrections can ship independently. |
| P3 | Requires owner decision | Changes to production page sizes, clamps or snapshot policy under O-3; any persistent active-tab preference for read-only report families. Use ephemeral per-draft editor selection. |
| Later | Deferred | Dedicated sales/purchase invoice designs awaiting activated types, general user/role administration and backup/restore screens without corresponding routes; wait for implemented workflows. Defer a More menu unless evidence from real strips justifies it. |
| Release | Requires release acceptance testing | Real-backend permissions and revocation, conflicts/retries, Web/Tauri parity, native accessibility, human task timings, bilingual financial/editorial review and preference migration on representative devices. |
 
## Shared implementation ownership

- **Field and layout.** Extend the shared Field abstraction and packages/ui tokens. Use one role resolver for input, select and picker wrappers. Keep date adornments, bilingual name pairs, parent account pickers, long hints and errors as explicit cases. Use container width after workspace tools and navigation have taken their space.
- **Lists.** Compose existing CollapsibleFilters, ColumnChooser, DataTable and Pagination into a shared toolbar. Page-owned queries provide supported filters, commands, authorized counts and full-scope totals.
- **Editors and tabs.** Reuse packages/ui/src/Tabs.tsx, shared visual tokens, existing command-bar/footer geometry and report formatters. Expose a common section/field focus contract. The owning editor supplies draft, field mapping, validation, capability and save boundaries.
- **Assistance and preferences.** Extend GuidedHost/focusTarget, the target registry and the authenticated preference store. Keep document changes, presentational navigation and explicit sensitive-data reveal on their existing paths.

## Working checklist

- [ ] Record fresh main SHA, changes since reconciliation, relevant merged/open PRs and evidence for each classification.
- [ ] Drop completed tasks; coordinate any overlapping slice with its current owner.
- [ ] Pilot P1 items through normal editor entry points and capture matched bilingual before/after evidence.
- [ ] Integrate P2 items incrementally, checking capabilities, absent tabs, long values, hidden fields and focus.
- [ ] Resolve owner decisions before enabling their dependent behavior; continue independent work.
- [ ] Record measured outcomes and outstanding release gates with evidence and responsible owners.

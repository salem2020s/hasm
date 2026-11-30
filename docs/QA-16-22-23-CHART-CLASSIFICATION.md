# QA-16, QA-21, QA-22, QA-23: chart of accounts and statement classification UX

Frontend only (shared Web/Tauri screens). No migration, no backend change, no change to account codes, financial history or the classification engine.

## QA-23 finding: version "source = manual" for template-loaded proposals

- Backend: `StatementMappingInput` carries `Source` ("manual" | "template"), validated (`invalid_value` otherwise) and stored per version (`source` 1 = manual, 2 = template). The server does NOT lose provenance and versions stay immutable.
- API client: `saveStatementMapping(entries, expectedVersion, note, source = "manual")`.
- Defect was in the frontend: `StatementMappingPage.save()` never passed `source`, so every saved version was "manual" even when the user loaded the suggestion from the templates and saved it unchanged.
- Fix (D-283, recorded in docs/DECISIONS.md; routine, reversible, no data change): the page keeps the loaded suggestion; a save sends `source = "template"` only when the entries saved EXACTLY equal that suggestion (same accounts, same sections). Anything else (manual entries outside the suggestion, edits that are not reverted) is "manual". Meaning of the field: how the SAVED content was produced. Existing history is not rewritten (earlier versions saved from a template remain recorded as "manual"; that cannot be corrected without a data change and is not attempted).
- Follow-up (not done, needs a decision outside this slice): the history shows the responsible user as the first 8 characters of the user id (`createdBy`), because the API returns only the id. A display name needs the version-list endpoint to return it (backend change). Version comparison and impact preview stay deferred (P3).

## Delivered

- QA-16: level tag and stronger logical indentation per tree level, group rows emphasised, `aria-expanded` expand/collapse buttons (Enter/Space), compact grouped row actions, kind column is group/postable only and the status column is active/inactive (an inactive leaf no longer shows a third state in the kind column), newly created account is highlighted, badged, scrolled into view and announced (code in the success message) with its parent chain opened, explicit automatic/manual code-mode indicator and placeholder.
- QA-22: search by code/name, "unclassified postable only" filter, hierarchical expand/collapse, direct/inherited/unclassified origin chip per row, live counts, sticky table header and sticky action bar (Save stays reachable), keyboard-focusable scroll region. Root groups without a section show a neutral "no section (normal)" state and are neither counted nor styled as errors.
- QA-23: version history as a table (version, date-time via the shared formatter, user, source, entries, note, current badge, view action).
- QA-21: after applying a chart template, a banner offers to review the suggested classification (only with `company.statementmapping.view`); it navigates to the classification screen where the suggestion is loaded by the user, reviewed and saved as a new version. Nothing is saved automatically and no approved version is overwritten.

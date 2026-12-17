# LW-M14 package note (Cloud, 2026-12-14): selection rationale, dependencies, activation boundaries

Brief: `docs/local-worker/ASSIGNMENT-LW-M14.md` (self-contained, pinned by SHA-256 at launch). Audit: `docs/local-worker/AUDIT-LW-M14-2026-12-14.md` and `audit-lw-m14.slices.json`. Status: PREPARED, NOT LAUNCHED. Audit stamp `origin/main` = `b743ce5a5b6f3f851f0e6d43d54f0b8d7c4afb24`. This file is Cloud documentation, not an authorization of anything beyond the brief.

## Why this package (selection rationale)
The source audit (see the audit file) found that almost every merged service with an existing permission code is now reachable (LW-M12 merged; LW-M6 and LW-M13 are delivered or running and cover the rest). What a file-level search still shows missing for Release 1:
1. Two owner-approved mandatory reports with no code at all (`docs/REPORTING-REQUIREMENTS.md` items 5 and 6; item 7 profitability needs posted COGS and stays closed by D-214).
2. Printing is limited to journal entries and cash vouchers (`PrintDocumentModel.cs:5-9`); SRS section 13 requires an independent A4/A5/thermal document designer for invoices and documents, and the merged engine has no standard templates and prints account ids instead of names (LW-M12 NEEDS N-326-10).
3. SRS section 13 lists reports for "banks" and "receivables"; the bank reconciliation engine has no report or export, and the allocation suggestion (SRS section 10) exists only as an unreachable pure function.
4. Three read/export gaps over already-wired data: tracking exports and an expiry register, the numbering register (nothing reads issued numbers), the document flow chain.
These are substantial (nine implementation milestones, each with service, endpoint, exports, real-PostgreSQL classes and a contract) and need no migration, no new permission code, no protected file and no owner decision.

## What was deliberately NOT chosen (and why)
Everything in the "Checked and EXCLUDED" list of the brief, in particular: allocation request/approve and cheque register routes (new permission codes: reserve R-1, R-2, startable only when the codes appear), 3.27 M2b (Cloud accounting design active: only the neutral reader is a late reserve item R-3), the LW-M13 and LW-M6 scopes, posting paths (D-214), migrations, 3.8D, 4.x security, the period-close probes (Critical, Cloud).

## Dependencies and ordering
M-A first (shared sealed-document reading), M-B soft-depends on M-A, M-D soft-depends on M-C (print composition), M-E to M-I are independent, M-J last. No milestone depends on LW-M13 or LW-M6 being merged; none depends on a Cloud wiring step to be TESTED (tests compose their own host, `Lw14EndpointTestSupport.cs`). Cloud-side prerequisites for ACTIVATION only: `Program.cs` lines, `AddHasmPrintSources()` after `AddHasmPrintApi()`, matrix rows, registry counts, error codes (all written by Local as REQUEST files in M-J).

## Activation boundaries (what stays inert)
- All routes are functions (`AddHasm...`, `Map...Endpoints`) until Cloud wires them; nothing is active by default.
- Production registers only the `purchase_order` document type (`CommercialEndpoints.cs:19`): the document reports show only registered types (today purchase orders) and are verified in the TEST composition; stated in the contracts.
- Allocation: read surface only; production composes `NoAllocatableDocumentTypes`.
- Tracking: per-company gate default OFF (offline Admin only); the exports surface the service's refusal code.
- Print labels: ids only unless the caller holds the entity's own view permission and scope (Cloud decision, D-048, fail-closed).
- Print: final documents only (N-326-9); the decorator is inert until Cloud calls the helper; no template is auto-published.
- M-A..M-I are read-only: no write route exists (the only writes are the shared exporter's own audit events).

## Overlap check with active work and how it is avoided
| Active or delivered work | Overlap | Avoidance |
|---|---|---|
| LW-M13 (`local/LW-M13`): commercial reconciliation, M3 template download, clearing balance report, purchase/sales document header endpoints, purchase accounting mapping | none by function | disjoint route prefixes and new directories; M-A/M-B read `SalesDocumentHeader` by SQL only (no use of M13 classes); no M13 file in the allow-list |
| LW-M6 (`claude/lw-m6-integration`): operational reports, stock valuation and stock-balance export, receivables statement, cheque report, designer | report infrastructure | own `...ReportDefinitions` lists (never `ReportDefinitions.All`); M-A..M-H do not touch `Reporting/*` existing files; stock exports and cheque/receivable statements excluded |
| LW-M12 (merged): print API, bank reconciliation and recurring API | M-C/M-D/M-E extend them | new files implementing existing interfaces; no merged file edited; new sub-paths only |
| LW-M6 `EndpointConstraintMatrixPart2Tests.cs` hits | string only | Local never edits matrices; ENDPOINT-MATRIX-REQUEST |
| UI F-1..F-6 (#808), Codex RM-8 | none | no frontend file; contracts written for Codex |
| CT-2 Lows (#810), Batch E, console/launcher PRs (#806, #797) | none | no access/security/launcher file |
| M2b accounting design (Cloud) | only reserve R-3 | R-3 limited to a neutral reader and gated on Cloud status |
| NC S7 cheques (`claude/nc-s7-cheques`) | none | no cheque or inbox file (cheque register is reserve R-2, catalog-gated) |
| Installer work | none | no installer file |

## Owner decisions that block anything
None block M-A..M-J. Owner/Cloud-side items recorded for the record, each with a fail-closed default inside the brief: export permission for the new reports (no export code exists; the view permissions gate both, D-048 default), label disclosure on prints (DECIDED default by Cloud: ids only unless the caller holds the master-data view permission and scope; still flagged for Cloud security review at integration), representative model beyond `SalesDocumentHeader.RepresentativeId` (REPORTING-REQUIREMENTS section 5 item 5). Reserve items R-1, R-2 (new permission codes, Q-CHQ-4, R-01), R-3 (M2b), R-4 (export codes), R-6 (S6 design), R-7 (security), R-10 (journal seam) are blocked by Cloud/owner and are written as such.

## Launch notes (not executed)
- Delivery is the console's fixed `git push` command (no Broker, owner decision 2026-12-14); it needs `Validated HEAD:` evidence in `docs/evidence/lw-m14/VALIDATION.md` for an ancestor commit with only evidence files changed afterwards. If the command is unavailable the worker writes `PUSH-PENDING` and tells the owner.
- Recheck immediately before launch: rerun `node scripts/ops/pre-assignment-audit.js --slices docs/local-worker/audit-lw-m14.slices.json --prs-json <pulls>`; if LW-M13 or LW-M6 has merged, nothing changes for this package; if `origin/main` moved, update the stamp in the brief and the SHA-256.
- Compact allowed list: the fenced block "Compact allowed-path list for `setup.sh --allowed`" in the brief (exact files and `dir/*` only; no `-Executable` entries).
- Package-level validation is mandatory before push (brief section "MANDATORY LOCAL VALIDATION BEFORE PUSH", owner decision 2026-12-14); evidence in `docs/evidence/lw-m14/VALIDATION.md`.

## Integration plan for Cloud (after delivery)
Review milestone by milestone against the REUSE list (no parallel re-implementation); apply the REQUEST files (Program.cs, print helper, matrices, registry, error codes); run `scripts/test-pg/cloud-validate.sh` for the PostgreSQL classes; independent full-diff review (Opus for the document-report accounting reads and the label disclosure) before any merge. The Local results are LOCAL EVIDENCE only.

## Owner additions (2026-12-14, approval of LW-M14)
- Start condition: after LW-M13 passed local validation and was delivered, in parallel with Cloud's review of LW-M13; route/file diff-check against `local/LW-M13` at the start and at each milestone start.
- Three statuses per milestone in FINAL.md: IMPLEMENTED / WIRED / OPERATIONAL; Local claims neither WIRED nor OPERATIONAL.
- Permissions: every existing view permission used for a new report/export/print route is a TEMPORARY fail-closed boundary, not a permanent authorization; new codes are PROPOSED in `docs/evidence/lw-m14/CLOUD-REQUESTS.md` per milestone (name, resource, privileged or not, why) for Cloud/owner review; routes stay unmapped/gated until decided. The earlier per-route "D-048 default" wording of export permissions is superseded by this.
- Delivery: the direct-push command is not a prerequisite; after full validation use the console `push` if it exists, else `PUSH-PENDING` and the owner pushes `git push origin HEAD:refs/heads/local/LW-M14` (`docs/LOCAL-WORKER-DIRECT-PUSH.md`).

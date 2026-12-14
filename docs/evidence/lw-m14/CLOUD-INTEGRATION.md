# LW-M14 Cloud integration summary (Cloud-owned; Local's files are unchanged)

Package: `origin/local/LW-M14` head b0daaab89e43310ad1b0a9fa81655c3cbc4a7b92 (UNTRUSTED until reviewed). Independent review (Opus): `docs/review-records/lw-m14-review.md` on `origin/docs/review-lw14` (verdict REQUEST CHANGES). Integration branch: `claude/lw-m14-integration` (merge of the package, then the separate commits below). No PR yet; the lead merges the branch into Batch-2.

## Status of the review findings

| Finding | Status | Where |
|---|---|---|
| H-1 errorcodes parity | FIXED: `messages.lwm14.ts` (AR and EN, merged in `messages.ts`), `errorCodes.test.ts` follows its documented procedure for `AllocationService` (tripwire entry removed, `AllocationService.cs` excluded from the `Receivables/` internal area, its codes translated) and records reviewed reasons for non-client literals; nothing loosened. See the CLOUD RECONCILIATION note of `ERRORCODES-REQUEST.md` | commit `fix(lw-m14): errorcodes parity` |
| M-1 Arabic print headings render as boxes | FIXED: no `num` class on `th` (numeric DATA cells keep it), the Arabic `#` heading is `م`; `StandardPrintTemplateGlyphTests` fails on the old code (verified) and uses the engine's own `BidiRuns` and `PdfFonts` glyph coverage; engine-rendered AR commercial_document A4 and stock_document thermal inspected | commit `fix(lw-m14): Arabic standard print template headings` |
| M-2 evidence and process | RECORDED as follow-ups, not fixed: per-milestone PLAN/RESULTS and METRICS files absent, zero-warnings rule unmet (16 test-file warnings), R-3/R-5/R-8 unstarted, R-4 inconsistency (FINAL.md says unblocked, the brief says BLOCKED) | backlog V-87 |
| M-2 (a), (b) conscious deferral (lows-cleanup) | R-3, R-5, R-8 (reserve items), the missing per-milestone PLAN/RESULTS/METRICS files and the R-4 contradiction are consciously DEFERRED: they are Local process / new-feature work, not review defects fixable here; (c) the 16 test-file compiler warnings are FIXED in the lows-cleanup branch without changing any assertion | backlog V-87 |
| L-1 `AlsoRequiresView` with `\|` | FIXED without widening access: `|` now means any one of the codes (`ReportDefinition.AlsoRequiresAny`, `LedgerReportService.DefinitionsAsync`); the mandatory view permission stays separate; endpoints still authorize per family | commit `fix(lw-m14): AlsoRequiresView` |
| L-2 .. L-6 | RECORDED | backlog V-80..V-84 |
| Wiring, permission requests | RECORDED, nothing wired or granted | backlog V-85, V-86 |
| Registry | DP-02 raise-only commit (separate, final) | `protected(registry): DP-02 raise-only (LW-M14)` |

## Not wired

The eight `AddHasm*` registrations and eight `Map*Endpoints` calls listed in backlog V-85 stay NOT wired. The existing view permissions are only a temporary boundary for exports; no wiring until the owner decides the export permission codes (V-86). No `PermissionCatalog` edit, no migration, no SQL.

## Evidence limits

PostgreSQL facts of the package (53 in 18 classes) are NOT VERIFIED by this integration (Local's 53/53 is LOCAL EVIDENCE); they run through `cloud-validate.sh` by the lead. Hosted CI has not run (no PR).

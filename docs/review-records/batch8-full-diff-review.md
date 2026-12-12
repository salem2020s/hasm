# Independent review record

* **Pull request:** none yet (local batch branch origin/batch/8-local; record kept on docs/review-batch8)
* **Head SHA reviewed (full 40 characters):** c79dc176fa281b0bf7aea181ebf7de04d3fb5afa
* **Reviewer context:** separate agents, NOT the author's context. Full-diff review of cef25819 vs main 9c9b876d: independent Claude Opus agent, read-only. Delta confirmation 5095fbc4..c79dc176 (confirmation commit 3a6b192b): independent Claude Sonnet 5.5, separate session. Reviewed heads: cef25819 (full diff), c79dc176 (delta; the bound head).
* **Scope read:** full diff origin/batch/8-local @cef25819 vs main 9c9b876d (25 commits, 38 files, +2723/-9); delta 5095fbc4..c79dc176 (7 files) in full. Details in the appendix (original text).
* **Checks run (commands and results):** Full-diff review: read-only git diff/show/grep, no build/test/PG. Delta: `dotnet test tests/unit/Hasm.Infrastructure.Tests --filter ChequeReceivablesReadUnitTests` 12 passed, 0 failed; `dotnet build src/backend/Hasm.Api` 0 errors.
* **Findings:** (verbatim from the appendix) Full review: M-1 Medium SecurityNoticeService.cs:72-74 reads is_identity_administrator / is_emergency from the raw user row, D-575 requires UserRow.TrustedEmergency(keys); impact nil today (not wired); fix in batch or record a wiring gate in PHASE-4.1 S5. L-1 PHASE-NOTIFICATION-CENTER.md s12 outdated; L-2 PROGRESS-REPORTING-PROCEDURE.md s6; L-3 BATCH8-INTEGRATION-NOTES.md counts/WIP; L-4 ReceivablesReadService.cs:54,70 unused ex; L-5 ReceivablesReadService.cs:51,67 in-memory filter; L-6 cheque endpoints validate before permission; L-7 SecurityNoticeReadTests.cs:39 admin connection, UnreadCountAsync cap; L-8 review record 6 not in batch. Delta: L-1, L-2, L-5, L-6, L-8 confirmed addressed; D-1 Low (no endpoint-level 403-before-400 test); D-2 Low (ReceivablesReadEndpoints parse before permission, inert surface; apply CanView-first before activation).
* **Blocker or High findings open:** none
* **NOT VERIFIED:** (verbatim from the appendix) any build/unit/PG/errorcodes-parity/geometry/desktop run on cef25819; registry vs pg-shard discover; CompanyConfigurationEndpoints status codes vs contract; S8 runbook accuracy; PHASE-3.15 tracker line refs; SESSION-ROTATION s20 provenance; 3.8E readiness claims; hosted CI. Delta: the PostgreSQL integration test ChequeReceivablesReadTests (new 403 assertions) was not run.
* **Verdict:** approve

Verdict basis (unchanged from the original text): the full-diff review found no Critical/High and one Medium (M-1, gates wiring); the delta confirmation at c79dc176 states "Open Critical/High: none. Medium: none. Verdict: approve (delta confirmation; adds to the full-diff review)".

## Design fidelity
* **References inspected (path or image name; the reviewer opened each personally):** none; no UI effect (backend read services and tests, no visible screen, component, token or UI string changed by this review scope; the frontend reservation note is in the appendix); functional-only
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable, no UI effect
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** none
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source only; others NOT VERIFIED
* **Design verdict:** functional-only (references not inspected; no screen changed)

## Appendix: original review text (unchanged)

# Independent full-diff review: origin/batch/8-local @cef25819 vs main 9c9b876d (25 commits, 38 files, +2723/-9)
Reviewer: independent Claude Opus agent, read-only (git diff/show/grep; no build/test/PG). First review of the cheque/receivables/notice read services and S8 tests (earlier records cover only 0071/0047/0048 and the S6 draft).

## Verdict: no Critical/High. One Medium (M-1) gates wiring; fix in batch or record an explicit wiring gate. Lows fixable in the batch PR.
## Passed (evidence in the agent report)
No migrations/SQL (S6 draft sha256 ca307d18..c400fa identical to feature/3.15-s6-register-draft @38d7697b). backend.yml registry raise-only: header 3145->3158 + SecurityNoticeReadTests 3, ChequeReceivablesReadTests 5, AccessApprovalRegressionTests 5; script sum 541->544 classes = 3158. D-579 identical on both branches, D-571..D-579 unique. Read routes GET-only, authorized, SELECT-only, no-store; company from session; branch scoping in SQL (cheques) / before totals (receivables); both view codes in no preset; money numeric(28,6) exact; paging bounded (limit 1-200, offset 0-100000, days 0-366, <=12 buckets, unknown params 400); receivables inert (NoReceivableDocumentTypes); notice service has no mark-read and is not registered; tests meaningful, none weakened; S8 regressions cover single use, cross-kind/company binding, cancelled/expired, fail-closed, stale revision.

## Findings
- M-1 Medium SecurityNoticeService.cs:72-74 reads is_identity_administrator / is_emergency from the raw user row; D-575 requires UserRow.TrustedEmergency(keys). A row edited outside the app could receive admin-audience notices. Impact nil today (not wired): load through verified UserRow or record a wiring gate in PHASE-4.1 S5.
- L-1 PHASE-NOTIFICATION-CENTER.md s12 outdated (this batch adds the S4 read service and S7 cheque/receivables pieces). L-2 PROGRESS-REPORTING-PROCEDURE.md s6 lists Batch 7/UI consolidation as pending (merged: c8e69ec0, 9c9b876d). L-3 BATCH8-INTEGRATION-NOTES.md says 543->544 (script: 541->544) and still reads WIP; update with real evidence before PR. L-4 ReceivablesReadService.cs:54,70 unused `ex` (CS0168). L-5 ReceivablesReadService.cs:51,67 loads all open items then filters/pages in memory; a broken hidden-branch row yields 409 invariant_violation (minor leak); record for activation. L-6 cheque endpoints validate params before permission (ChequeReadEndpoints.cs:74-84,115): 400 vs 403 inconsistency. L-7 SecurityNoticeReadTests.cs:39 uses admin connection (runtime role SELECT path untested); UnreadCountAsync caps at 200 silently (SecurityNoticeService.cs:94). L-8 review record 6 (docs/review-3.15-s6-draft-6) not in the batch; M-K/M-L are wiring/activation gates to reference in PHASE-3.15 tracker rows.
- Info: frontend reservation (messages.ts, errorCodes.test.ts, messages.chequesreceivables.ts) vs COORDINATION NC-S5/S6 row; earlier Claude batches did the same for parity; lead to confirm.

## NOT VERIFIED
Any build/unit/PG/errorcodes-parity/geometry/desktop run on cef25819; registry vs pg-shard discover (separate agent: equal at 3158 per earlier run); CompanyConfigurationEndpoints status codes vs contract; S8 runbook accuracy; PHASE-3.15 tracker line refs; SESSION-ROTATION s20 provenance; 3.8E readiness claims; hosted CI.

## Delta confirmation 5095fbc4..c79dc176 (L-1, L-2, L-5, L-6, L-8)
Independent reviewer (Claude Sonnet 5.5, separate session); head reviewed c79dc176fa281b0bf7aea181ebf7de04d3fb5afa. Delta read in full (7 files). Commands run: `dotnet test tests/unit/Hasm.Infrastructure.Tests --filter ChequeReceivablesReadUnitTests` (12 passed, 0 failed); `dotnet build src/backend/Hasm.Api` (0 errors). The PostgreSQL integration test (ChequeReceivablesReadTests, new 403 assertions) was NOT run: NOT VERIFIED.
- L-6 closed for the service: ListAsync and DueSoonAsync now authorize (VisibleAsync) before validation; CanViewAsync uses the same HeldPermissionCodes check as VisibleAsync, so no divergence; company scope unchanged (non-member has no codes, denied). Endpoints call CanViewAsync before parameter parsing and, when denied, route through the service for the identical Forbidden mapping; no information leak (empty query, same response as before). Authorized callers still get 400 for bad parameters.
- Finding D-1 (Low): the endpoint-level 403-before-400 ordering has no test of its own (only service-level Forbidden-with-invalid-query and CanViewAsync assertions). Acceptable as Low: the endpoint code is three identical guard lines and the service already refuses; recommend an endpoint test with the next endpoint change.
- Finding D-2 (Low, unchanged code): ReceivablesReadEndpoints (Items, Ageing) still parse and 400 on parameters before the service permission check, so an unauthorized caller can distinguish 400 from 403 (no data leak; the surface is inert while no receivable document type is registered). Follow-up: apply the same CanView-first guard before activation.
- L-1, L-2, L-5, L-8 (documentation only): the PHASE-NOTIFICATION-CENTER section 13, the PROGRESS-REPORTING-PROCEDURE rows (Batch 7 merge c8e69ec0, UI consolidation 9c9b876d, matching the handover state) and the PHASE-3.15 and PHASE-3.17 activation gates are accurate and consistent with the code; no contradiction found.
- Open Critical/High: none. Medium: none. Verdict: approve (delta confirmation; adds to the full-diff review above).

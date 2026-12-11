# Independent review record

* **Pull request:** #684
* **Head SHA reviewed (full 40 characters):** 91c7923c75112564754c692a95be67e18eafee6b
* **Reviewer context:** separate Claude subagent (model family: Claude Sonnet 5.5), launched by lead session d3cb60d9-cd0c-5655-9115-f8a54019baee; independent of the author's context. Prompt summary: review the FULL diff origin/main...head of PR 684 (tools/loadtest by-id item/party scenarios), verify the tools-only scope claim, read-only behaviour, route match with the backend, rerun tests, README accuracy.
* **Scope read:** full diff 623d8050ddd7fecbcfa45db9506ca315b3aa8545..91c7923c (5 files: tools/loadtest/README.md, lib/endpoints.js, lib/perf.js, loadtest.js, tests/perf.test.js; 20 insertions, 3 deletions); plus lib/perf.js collectIds and runPerf, and backend src/backend/Hasm.Api/Company/InventoryEndpoints.cs and PartyEndpoints.cs route tables.
* **Checks run (commands and results):** git rev-parse HEAD equals the brief SHA; git diff --stat against the merge base: only the 5 files above under tools/loadtest, no production code, no protected file (tools/verify/**, workflows, CODEOWNERS, required-checks, CLAUDE.md untouched). node --test tools/loadtest/tests/smoke.test.js tools/loadtest/tests/perf.test.js: 23 tests, 23 pass, 0 fail. Route check: backend maps GET /api/v1/company/inventory/items/{id:guid} (InventoryEndpoints.cs line 49) and GET /api/v1/company/parties/{id:guid} (PartyEndpoints.cs lines 47 and 53); the new endpoint entries use the same base and the same shape as the existing journalGet. Read-only check: runPerf issues every request through client.request("GET", ...) (perf.js line 98) with ids collected by GET list calls (collectIds); the new scenarios only select GET endpoint names (itemGet, partyGet); no write endpoint is referenced. The existing perf target guards (acknowledgement, port 5433 required, 5432 refused) are unchanged and still covered by the passing tests.
* **Findings:** Low, tools/loadtest/lib/perf.js lines 68-69: rows() counts 1 for any non-null JSON body, so a 200 with an unexpected body shape is reported as 1 row; same convention as lookup_stock_doc_by_id, cosmetic only, accepted. Low, tools/loadtest/README.md: accurate for the added scenarios and the F-180 comparison; no inaccuracy found. No Critical, High or Medium findings.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** an actual perf run against a live backend (no seeded 5433 company was run in this review; only the unit and smoke tests with a stub client were executed); the item/party by-id response bodies were not compared with the live API; hosted CI status on this head (verify-head.js not run by this reviewer).
* **Verdict:** approve

## Design fidelity (required for every PR that changes a visible screen, layout, component, token, workspace tool or UI string; otherwise write "no UI effect" and why)
* **References inspected (path or image name; the reviewer opened each personally):** none required; no UI effect (tools/loadtest Node CLI only, no screens, tokens or UI strings)
* **Requirement checklist (ID, requirement, measured value vs target, DONE / DEFERRED with tracker row / OPEN):** not applicable, no UI effect
* **Side-by-side image paths (reference vs production, per screen, locale, viewport, tool state):** not applicable
* **Measured values (gates G1 to G8 of `docs/DESIGN-FIDELITY-DOD.md`, rechecked by the reviewer):** not applicable
* **Evidence layers (source / browser mock / real backend / native Windows/Tauri), each stated separately:** source-level only (unit tests with a stub client); real backend, browser and native NOT VERIFIED
* **Design verdict:** no UI effect; design gate not applicable

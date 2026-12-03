# Independent review record

* **Pull request:** #418
* **Head SHA reviewed (full 40 characters):** 3fabba22a4f9546983192ff0ae76bc392647d41d
* **Reviewer context:** separate agent (Claude Sonnet 5.5), not the author's context; adversarial prompt, full diff against origin/main (merge base da3e0a00; branch is 9 commits behind main)
* **Scope read:** full `git diff origin/main...3fabba22a4f9546983192ff0ae76bc392647d41d` (9 files: ListParameters, MinStock/StockBalance endpoints, ListPaging, Paged, ListParametersTests, PagingStabilityTests, backend.yml, D-365); every TryParse/Clamp site of the backend; all api-client and page callers of limit/offset; backend tests that send limit/offset
* **Checks run (commands and results):**
  * isolated 5433 PostgreSQL run (run-isolated.sh, filter on touched classes): 147 executed, 144 passed, 3 FAILED (see H-1); PagingStabilityTests 2/2 passed
  * ListParametersTests (Hasm.Api.Tests): 66 passed
  * ci-guard with --base merge-base: no weakening (against current origin/main it reports a frontend count drop only because the branch lacks the 9 newer main commits)
  * check-docs: passed
  * mutation: stock-ledger ORDER BY date only -> PagingStabilityTests ledger test FAILED (caught); balances ORDER BY b.item only (code and warehouse tiebreakers removed) -> NOT caught (both tests passed); restored, tree clean
  * frontend: no frontend file changed; all callers sent limits are 1..500 (10,20,25,50,100,200,500; limit 0 is never sent, the client skips falsy); GL (5000 clamp) and audit endpoints are untouched
* **Findings:** 1 High (H-1), 2 Medium, 3 Low (details below)
  * H-1 (High) tests/integration/Hasm.Database.IntegrationTests/InventoryApiTests.cs:72, CustomerGroupApiTests.cs:77, PartyRoleApiTests.cs:131 assert `limit=1000` is clamped (200 with total 3). The PR now refuses it with 400, the tests were not updated, three PostgreSQL tests fail (reproduced); CI would be red. Fix: change those assertions to the 400 invalid_request refusal and keep the count (the author lists the behaviour change but did not change the tests).
  * M-1 (Medium) PagingStabilityTests balances/min-stock/low-stock walks do not detect removal of the code/warehouse tiebreakers (mutation survived), because the unique codes and plan order make the unpaged and paged results equal anyway. Assert the ORDER explicitly (sorted by item code then warehouse code, as already done for min-stock) for balances and low-stock.
  * M-2 (Medium) mixed error vocabulary inside the min-stock endpoints: bad itemId stays `validation_failed`, bad limit/offset is `invalid_request` (the author states the change); invalid_request already has AR/EN text in other screens' catalogs (att., pr., ca., notes.) but none under a stock/min-stock prefix, so the generic status text would show; no current caller can trigger it. Record or align.
  * L-1 (Low) the stock-movement and balances export (format=csv...) is validated for limit before the export branch, so an export URL with a stale limit above 200 is now 400 although the comment says paging does not apply to exports; no caller sends one. 
  * L-2 (Low) validator accepts a leading plus sign and surrounding whitespace (\"+5\", \" 7 \"); doc says only ASCII digits; no test for \"+5\". Duplicate keys (limit=5&limit=6) join to \"5,6\" and are refused (fine, untested).
  * L-3 (Low) other lists (journal, cash, commercial, stock documents, stocktakes, imports) still clamp silently, so D-365 (c) \"nothing is silently clamped\" holds only for the migrated endpoints; scope statement should say so.
  * Verified OK: no int.TryParse for limit/offset remains in Hasm.Api (only ReverseProxy settings); field names offset/limit correct; locale and full-width digits, overflow, negative, 0, over-max refused; response fields only added; unique upper(code) indexes exist on units/groups/items (migration 0012) and cost entries have unique (position, seq) (migration 0014); no migration, no permission or company-scope change; D-365 is unique (D-364 is on PR 417 branch feature/phase-3-13-s4d3-5c-kc-column).
  * Registry: 2270 -> 2272 equals the 2 new PostgreSQL tests (PagingStabilityTests: 2). PR 417 sets 2286 (2270 + 16). Whichever of 417/418 merges second must raise the registry to 2288 (2270 + 16 + 2); the class list of both must be merged, and the company migration numbering is untouched by 418.
* **Blocker or High findings open:** H-1
* **NOT VERIFIED:** full PostgreSQL suite and CI on the merged result; frontend npm test (no frontend change, not run); the exact registry per-class sum by tools/verify/pg-trx-check.js
* **Verdict:** request changes

# Independent review record: Q-L36 ready packages (C9a access adapters and helpers, C6 report designer and print outline helpers, C5 cheque write helpers, catalogue and adapter WP-C5-1, C4 allocation read and panel logic)

* **Pull request:** none (Local integration candidate `local/q-l36-ready-packages`, target `feature/batch-1-2-cloud`, integration head 0657114b9458de1f72adf4b8fb6a369e23b9beda)
* **Head SHA reviewed (full 40 characters):** 17f301686eb27d0c2581c90be54cf3633c260672 (full-diff review at 9101c4d8b7a133a17c55501f74311b916f1e9969 above, plus the delta confirmation below)
* **Reviewer context:** separate Local agent, Claude Opus 5.5, not the author (reviewer D; author is agent A); I did not write any of the code under review. Prompt summary: Opus review of the full diff of `local/q-l36-ready-packages` against the integration head, first at 2ef4e1219089 and then, after a lead delta message, at the final head 9101c4d8b (merge of the integration head plus WP-C5-1). Check each package against CLEARANCE-C9a, C6, C5 and C4 and their delta reviews. (1) The access transport and path guard: `%2e%2e` in any case mix, `.%2e`/`%2e.`, `?`, `#`, encoded separators, non-GUID ids including `approvalRequestId`; the permission diff never grants; nothing is frontend-only. (2) `isSafePathShape` extraction is behaviour-neutral. (3) C6 byte limit, If-Match, outdent. (4) C5 non-zero exact-string money, idempotency fingerprint and 412 renewal, endorsed filter, refusal mapping without invented codes, 36 texts from the clearance. (5) C4 data-less, no invented accounting rule. (6) WP-C5-1: L-11 fixtures, C5-G6 note control characters and 500/501 boundary, If-Match, exact money, 18 codes against the server, unwired. No wiring may exist. Rerun the suites and compare with the integration head, mutation-probe, record, commit.
* **Scope read:** the full diff `origin/feature/batch-1-2-cloud...9101c4d8b` (merge base = the integration head 0657114b; 28 files, +2570/-4: `lw/ops/clientTransport.ts` (edited), new `access/transport.ts`, `access/accessAdmin.ts`, `lw/ops/reportDesigns.ts`, `reportDesignModel.ts`, `printTemplateOutline.ts`, `lw/ops/chequeWrite.ts`, `lw/allocationRead.ts`, `pages/AccessAdmin/accessAdminHelpers.ts`, `pages/Lw27/cheque-write/{chequeInput,idempotency,refusal,targets,visibility}.ts`, `messages.lwb1.chequewrite.ts`, `pages/Lw26/allocation-panel/allocationPanelLogic.ts`, their tests, `CLOUD-REQUESTS.md` and `Q-L36-STATUS.md`). `git merge-tree --write-tree` of integration and head: clean. The delta 2ef4e121..9101c4d8 adds only the integration merge (already integrated content) and the two WP-C5-1 files plus STATUS. Clearances read on integration: CLEARANCE-C9a (sections 1, 3, 4, D-2, D-4, D-7, D-11), C6 (sections 1A, 6, 9, 11), C5 (sections 1, 4.2 to 4.5, 5, 6), C4 (sections 1 to 6) and the four delta reviews. Server source read: `AccessEndpoints.cs`, `ReportDesignerEndpoints.cs`, `ReportDesignStore.cs` (size rule), `ChequeWriteEndpoints.cs`, `ChequeRegisterService.cs`, `AllocationReadEndpoints.cs`, `RequestLimits.cs`, `format.ts` (numeral system).
* **Checks run (commands and results):** I used a scratch worktree of the head, which I later removed. All heavy steps ran under the `flock -o` heavy lock, after `npm ci --offline --ignore-scripts --no-audit --no-fund` (the lockfile is the same in both heads).
  * At 2ef4e121:
    * (a) api-client `npx vitest run`: 21 files, 353 passed. That is the author's 327 plus my 26 probes.
    * (b) api-client `npx tsc -p . --noEmit`: exit 0.
    * (c) web `npx vitest run` (full suite, including my one web probe file): 208 files, 3323 passed, 7 failed in 3 files: `errorCodes.test.ts` 5, `messages.test.ts` 1, `mobileFormsCss.test.ts` 1.
    * (d) `npm run build` (web `tsc -p .` plus vite): exit 0.
    * (e) `node tools/verify/check-qa.js`: OK.
    * (f) 21 mutants M1-M21, each run against the author's tests only: all killed.
  * At the integration head 0657114b, the same 3 web files: the same 7 failures, test by test, and the same list of 52 missing literal keys. The 7 are pre-existing and none comes from the candidate. No new key family (`lwb1.chqw`, `lwb1.alloc`, `acl`) is among the missing keys.
  * At the final head 9101c4d8:
    * api-client full vitest: 22 files, 367 passed. That is the author's 341 plus my 26. This reruns the full suite after the author's late removal of the `length > 40` check.
    * api-client tsc: exit 0.
    * web full vitest: the same 3323 passed and the same 7 pre-existing failures.
    * `npm run build`: exit 0.
    * check-qa: OK.
    * M1-M21 re-run: all killed.
    * 12 WP-C5-1 mutants W1-W12: 11 killed, W9 survived (L3).
  * Reviewer probes (scratch tests, not committed):
    * A fuzz equivalence of the old `allowed()` (copied from integration) and the new `isSafePathShape`-based guard. It covers every `OPS_ROUTE_PREFIXES` entry, 4000 random suffixes each, built from `.`, `..`, `%2e`, `%2E`, `%2f`, `%5C`, `?`, `#`, whitespace, `\`, `%3f`, `%252e` and `&`: identical results.
    * 22 access-path negatives, each refused: `%2e%2e`, `%2E%2e`, `%2e%2E`, `.%2e`, `.%2E`, `%2e.`, `%2E.`, `..`, `.`, a trailing `%2e`, `?`, `#`, `%2f`, `%2F`, `%5c`, `%5C`, `\`, a space, a newline, the bare prefix, a near-prefix and a foreign prefix.
    * Bad ids sent through 11 adapter calls, with zero transport calls: non-GUID, nil GUID, braced GUID, `?`-suffixed GUID, `../roles` and `%2e%2e` as path ids, as `approvalRequestId` in the body and in the DELETE query, as `scopeId`, and as the `userId` filter.
    * GET with a body is refused, and so is the PATCH method.
    * Cheque amount refusals: `0`, `0.000000`, `1e3`, `1,000`, `.5`, `5.`, `+1`, `0x10`, `Infinity`, `NaN`, a full-width digit, a 7-decimal value, 1e18 and 41 characters. `999999999999999999.999999` is kept exactly as text.
    * Fingerprint: ignores the key and renews it on `1.5` changed to `1.50`.
    * Refusal mapping: unknown codes fall back, and 412 renews the key.
    * Endorsed is filtered at any position.
    * `saveDecision` sends only on set equality.
  * The scratch worktree was removed and the record branch is clean.
* **Findings:** 0 Critical, 0 High, 1 Medium, 4 Low. The focus points in order:
  * (1) C9a security holds.
    * `isAllowedAccessPath` requires the `/api/v1/access/` prefix plus a non-empty rest. It refuses any `?` and then applies the shared shape rule: whitespace, `\`, `#`, `%2f` and `%5c` in any case, and every dot-segment in any mix of `.` and `%2e`.
    * Every path id, including both DELETE `approvalRequestId` query values and the body `approvalRequestId`, goes through `guid()`, which refuses the nil GUID. `scope` is checked against the four server names, `scopeId` is a GUID or null, and `limit` and `before` are non-negative safe integers. Query values are `encodeURIComponent`-encoded under fixed keys.
    * Each negative has an author test or one of my probes, and the mutants removing `?` (M6), the `approvalRequestId` GUID check (M7) or the scope check (M8) are killed.
    * `diffPermissions` and `saveDecision` only compare sets. `send` requires the re-read set to equal the baseline (M20 killed), and nothing here builds a grant.
    * `tabsForGrants` reads company-scope grants only, as D-2 requires (M21 killed). It is presentation only, and the server re-checks every call (`AccessService` `HasCompanyWide`/`CanGrant`).
    * No access route is wired: no production `AccessTransport` exists, which is held as Q-L36-1.
  * (2) The `isSafePathShape` extraction is behaviour-neutral. The new `allowed()` still tests whitespace, `\` and `#` on the full path, then strips the query and applies the shared rule. The rule repeats the first test on the bare path, which is redundant but harmless. The fuzz comparison is identical. The Q-L14 dot-segment mutants M1 (single dot), M2 (case-sensitive `%2e`), M3 (no folding) and M4 (`%5c` dropped) are killed, and so is M5 (`#` dropped from the shared rule), by the existing `clientTransport` tests plus the new access tests.
  * (3) C6 matches the clearance and the server.
    * `DESIGN_BODY_MAX_BYTES` is 70,000, equal to `ReportDesignerEndpoints.MaxBody` and to criterion (1) (M9 killed). The store's 65,536-octet rule stays the server's `design_too_large`, and `effectiveLimits` defaults `maxBodyBytes` to 65,536 as served.
    * Other bodies are limited to 16 KiB, which is `RequestLimits.Action`.
    * `If-Match` is sent on versions, share and disable via `revision()` (M10 killed). Export is a descriptor only.
    * All 48 listed refusal codes exist in backend source, so none is invented. Cells are never converted to numbers.
    * `outdentNode` makes the node the next sibling of its parent (M11 killed), and the reducers refuse a void or text parent.
    * Status mapping: the adapter passes the 400 to 501 answers through unchanged, and the screen-level states of section 6 belong to the held WP-C6-4.
  * (4) C5 helpers match the clearance and the server.
    * `checkAmount` accepts only digit text with at most 18 integer and 6 fraction digits, 40 characters at most, and at least one non-zero digit (M12 killed). It returns the text unchanged (M16 killed), matching `ChequeRegisterService` (`amount > 0`, below 1e18, scale 6).
    * The text limits match the server: bank 200, number 64, note 500, control characters as in `char.IsControl`. `before_issue_date` is compared as ISO strings.
    * Idempotency: the fingerprint excludes the key (M15 killed). The key is renewed after success, `idempotency_key_reused`, Reload and 412 (M14 killed), and kept on a transient failure, with the unknown-outcome warning on a changed payload.
    * `availableTargets` drops `endorsed` at any position, keeps the server order and embeds no state table (M13 killed).
    * `mapChequeRefusal`: all 18 listed codes and `idempotency_key_invalid` occur in the cheque backend source. Any other answer falls back with the code shown and no success (M19 killed).
    * `messages.lwb1.chequewrite.ts`: all 36 AR and 36 EN texts are byte-identical to the clearance section 5 table, compared by script with no extra key. The Arabic reads correctly, and no text claims posting.
  * (5) C4 is data-less and fail-closed.
    * `canShowAllocationsTab` needs `saved`, the server-stated `allocatable` and `canView` all to be true (M17 killed). No document-type table exists.
    * The suggestion route is not wrapped, and the adapter is GET only. Amounts must be strings (M18 killed), and a wrong shape is an error, never an empty list.
    * Both routes exist in `AllocationReadEndpoints.cs`, and the 409 `allocation_voucher_party_missing` code exists in source.
  * (6) WP-C5-1 at 9101c4d8 matches section 6 and the delta review release.
    * L-11: `endorsed`, empty, `Deposited`, `stopped` and `re_presented` are refused before the transport, and the six reachable names pass (W1 killed).
    * C5-G6: `\n`, `\r\n`, `\t`, U+0085, U+0000 and U+007F in the note are refused, 500 characters pass and 501 are refused (W2 and W3 killed). This matches the server's `Clean(note, 500)` after trim.
    * `If-Match` is the revision on every transition (W4 killed).
    * Money: `^\d{1,18}(\.\d{1,6})?$` plus a non-zero digit, sent unchanged as a JSON string (W5 and W6 killed). The server reads `Amount` as `string?` and parses it with `AllowDecimalPoint` (`ChequeWriteEndpoints.cs` 35 and 51), so the wire format is correct. The source hygiene test forbids `Number(`/`parseFloat(`.
    * The 18 `CHEQUE_WRITE_REFUSAL_CODES` are the same list as `refusal.ts`, all present in the server source.
    * Unwired: `/api/v1/company/cheques` is not in `OPS_ROUTE_PREFIXES`, and nothing outside its test imports `chequeWrite.ts`.
  * No wiring or registration: I grepped every new module name across `src/frontend` excluding tests. Only `accessAdminHelpers.ts` imports `access/accessAdmin` (types), and only `allocationPanelLogic.ts` imports `allocationRead` (types). The `reportDesigns` hits are the pre-existing, unchanged `ReportDesignsPage.tsx` and `lw/routes.ts` names. No `index.ts`, `lw/index.ts`, `ops/index.ts`, `App.tsx`, `screenRegistry.tsx` or catalogue index is edited.
  * **M1 Medium, `pages/Lw26/allocation-panel/allocationPanelLogic.ts` `displayDigits`.**
    * The problem: it chooses Arabic-Indic digits from the UI language (`lang === "ar"`). HASM chooses digits from the company display setting `numeralSystem` (`format.ts` `applyNumerals`, `DEFAULT_FORMAT.numeralSystem = "latin"`, `useDisplayFormat`), independent of the language.
    * The effect: once mounted, an Arabic user whose company uses Latin numerals (the default) would see allocation amounts in Arabic-Indic digits while every other amount on screen is Latin. The helper also duplicates a shared formatting function.
    * The fix: take the `DisplayFormat` (or `Pick<DisplayFormat,"numeralSystem">`) and delegate to `applyNumerals` (or `formatAmountText` if trailing-zero policy is wanted), with the H6 fixtures for both numeral systems. The helper is unwired, so nothing is shipped wrong today. Per the Per-task rule this should be fixed before integration, or tracked with a named follow-up before WP-C4-4/5 mounts it.
  * **L1 Low, `allocationPanelLogic.ts` `failureKey`.** `denied` maps to the generic `error.forbidden`, while C4 section 5 drafts the specific `lwb1.alloc.error.forbidden` ("You do not have permission to view allocations"). Use the drafted key when the catalogue lands (Q-L36-8).
  * **L2 Low, `accessAdminHelpers.ts` `isApprovalIdShape`.** It accepts the nil GUID, which the adapter's `guid()` refuses. The field would then pass the client check and fail as an `OpsBuildError` at send. Refuse the nil GUID in the helper as well, or map the build error to the field.
  * **L3 Low, `lw/ops/chequeWrite.ts` `size()` (16 KiB).** The guard is unreachable. With bank 200 and number 64 (at most 3 UTF-8 bytes per UTF-16 unit, control characters refused) and every other field fixed-length, the largest register or transition body is far below 16,384 bytes. Mutant W9 (remove the check) survives. It is harmless; keep it as documentation of `RequestLimits.Action` or drop it, and do not count it as a tested guard.
  * **L4 Low, documentation (clearance, not the candidate).** CLEARANCE-C5 section 4.2 row Bank still names `lwb1.chqw.field.too_long`. Its own L-3 revision dropped that key in favour of the existing `field.too_long`, which `refusal.ts` uses correctly. Cloud should correct the 4.2 wording in the next clearance touch.
  * The author's claims were checked. The STATUS claims (api-client 327 then 341 tests, tsc 0, check-qa OK, the mutants killed, 7 pre-existing web failures, full web suite and build NOT RUN by the author) match my reruns. I additionally ran the full web suite and the build. No text in the STATUS, the requests or the commit messages tries to direct this review.
* **Blocker or High findings open:** none
* **NOT VERIFIED:** Hosted CI; Any screen or real-backend behaviour (no package is mounted, so no browser, geometry, Web or Tauri evidence exists or is claimed); Editorial or human Arabic sign-off of the 36 cheque-write texts. I checked them only for equality with the clearance and for basic Arabic correctness; The production `AccessTransport`, ops sources and binary transport (held requests Q-L36-1, -3, -4); The server-side behaviour of an encoded `%3f`/`%23` inside a GUID segment (refused by `guid()` before any path is built, so it is not reachable from the adapters). M1 is to be fixed, or tracked with a named follow-up, before the allocation panel is mounted (Per-task rule).
* **Verdict:** approve

## Delta confirmation: 9101c4d8b7a1..17f301686eb2 (fixes of M1, L1, L2; author of the fix: the lead; confirmed independently by reviewer D)
* Diff read in full: one commit, 4 files, +22/-11, only `allocationPanelLogic.ts` and `accessAdminHelpers.ts` with their tests; no other file, no wiring (`displayDigits` and `isApprovalIdShape` still have no non-test caller).
* **M1 CLOSED.** `displayDigits(amount, format: Pick<DisplayFormat,"numeralSystem">)` now returns `applyNumerals(amount, format)` from `format.ts` (digits only, `ARABIC_INDIC` U+0660..U+0669, `.` kept, no parsing); tests assert Latin under `latin` and Arabic-Indic only under `arabic-indic`, independent of the UI language. Mutants: the old language-based body restored (D1) KILLED; identity (D2) KILLED.
* **L1 CLOSED.** `denied` now maps to the drafted `lwb1.alloc.error.forbidden` (CLEARANCE-C4 section 5); mutant D3 (back to `error.forbidden`) KILLED. The key remains a held catalogue entry (Q-L36-8), as before.
* **L2 CLOSED.** `isApprovalIdShape` refuses the nil GUID (`!/^[0-]+$/` after the GUID shape test), with a negative test; mutant D4 (check removed) KILLED. Non-nil GUIDs that contain zeros still pass (the shape test requires hex groups; only all-zero text is refused).
* **L3 and L4 stay open as recorded** (dead 16 KiB guard; Cloud wording fix in CLEARANCE-C5 4.2).
* Checks run at 17f301686 (scratch worktree, removed; `flock -o` heavy lock; `npm ci --offline --ignore-scripts --no-audit --no-fund`): web `npx vitest run src/pages/Lw26 src/pages/AccessAdmin`: 10 files, 76 passed; web `npx tsc -p . --noEmit`: exit 0; `node tools/verify/check-qa.js`: OK; mutants D1-D4: all KILLED; worktree clean after the probes. Not rerun on this head: the full web suite and build (the delta touches only the two helper files and their tests; the 9101c4d8 results above stand for everything else) and hosted CI.
* Delta verdict: approve (no Critical, High or Medium open; L3, L4 open as Lows).

## Design fidelity
Functional-only review. The candidate adds pure helpers, adapters, tests and one draft catalogue file. No screen, layout, component, token or route is mounted, and no reference images apply to this change. The design fidelity gate of the later mounting packages (C9a screen, C6 WP-C6-4/6, C5 WP-C5-3/5, C4 WP-C4-4/5) stays open and is not assessed here.

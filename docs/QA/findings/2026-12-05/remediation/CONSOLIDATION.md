# Consolidation of the 2026-12-05 audit findings

- Scope: all 45 finding files (`F-*.md`) and all 3 validation files (`V-F-*-validation.md`) in `docs/QA/findings/2026-12-05/`, branch `audit/weekly-budget-2026-12-05`, code base `3dfb0f15`.
- Status: DOCUMENTATION ONLY. Every finding is an auditor's reading of the code. No test, build, benchmark or Windows run was executed by the auditors or by this consolidation. Only F-120, F-121 and F-221 have an independent validation file, and that validation was also by reading only.
- Nothing here approves an owner decision. Items that need one are marked **OWNER DECISION REQUIRED**. Routine technical choices fall under the standing authorization (CLAUDE.md, D-048) and must be recorded in `docs/DECISIONS.md` when they are made.
- Corrected classes use four labels: **defect**, **planned functionality** (an existing roadmap phase or decision covers it), **known limitation** (already recorded and deliberately deferred or retained), **improvement**.

## 1. Complete table

"Claimed" means the value in the finding file itself. Where the AUDIT-SUMMARY index differs, that is listed in section 2. Validation: "validated by V-... (reading)" appears only when a V file exists.

| ID | Title (short) | Claimed sev. | Claimed class | Validation | Corrected class (evidence) | Roadmap / SRS / decision cross-ref | Cluster |
|---|---|---|---|---|---|---|---|
| F-100 | Stock document by id: 403 vs 404 existence oracle | Low | Suspected issue | unvalidated | defect (Low), against the project's own no-oracle rule | D-303, D-304, D-308; Phase 5.2 security hardening | C10 |
| F-120 | Automatic stock journals editable through the generic journal update | Medium | Confirmed defect | validated by V-F-120 (reading): partly correct | **known limitation** (deliberately kept: S4D3-5 plan item 10; D-421 plans detection for commercial COGS only) **plus a defect** for the R9 aggravation (0020:479-489 guard refuses only Source=1) | D-421, D-383, D-048; Phase 3.27 cited | C1 |
| F-121 | Item group / inventory-account change with stock on hand splits value across GL accounts | Medium | Confirmed defect | validated by V-F-121 (reading): confirmed, plus a third trigger (group reparent) | defect (unchanged) | D-364, D-048; no roadmap item covers it (V-F-121) | C2 |
| F-140 | Real-backend E2E lacks posting/close/attachment/backup flows | Medium | Improvement | unvalidated | improvement (test coverage) | Phase 4.0 verification infrastructure, Phase 5.3 acceptance | C9 |
| F-141 | Attachment retention/removal have no concurrency tests | Medium | Improvement | unvalidated | improvement (test coverage) | Phase 3.12 / 4.6 (retention) | C9 |
| F-142 | Permission matrix only covers mutating routes; stale stock-route exclusion | Low | Improvement | unvalidated | improvement | Phase 5.2 | C9 |
| F-160 | Pinned-command id regex rejects hyphens: 20 commands cannot be pinned | Medium | Confirmed defect | unvalidated | defect (spot-checked, see section 3) | D-428, D-048; Revision 5 R5-4a | C6 |
| F-161 | Revision 6 tracker says pilot unmerged; on main (PR 522); handoff silent | Low | Confirmed defect (docs drift) | unvalidated | defect (documentation only) | D-424, D-426, D-435 | C11 |
| F-162 | Command palette lacks "My notes" and "Security" | Low | Improvement | unvalidated | improvement | D-410, D-430, D-432, D-437 | C6 |
| F-180 | Unpaged full-collection endpoints used to look up one record | Medium | Confirmed defect (scalability) | unvalidated | improvement / planned (no correctness effect; Phase 5.1 performance and load validation) | D-362; Phase 5.1 | C7 |
| F-181 | Import apply: one transaction, up to 50,000 audit events, audit-stream lock | Medium | Suspected issue | unvalidated | unverified performance risk; Phase 5.1 | D-063; Phase 5.1 | C7 |
| F-182 | Ledger report SQL rescans the whole ledger per page | Medium | Suspected issue | unvalidated | unverified performance risk; Phase 5.1 | Phase 5.1 | C7 |
| F-183 | Company-wide exclusive advisory lock serialises stock posting | Low | Improvement (deliberate design) | unvalidated | improvement (deliberate design, D-304) | D-304; Phase 5.1 | C7 |
| F-184 | count(*) OVER() and unindexed contains-search on transaction lists | Low | Improvement | unvalidated | improvement | Phase 5.1 | C7 |
| F-200 | `-ServiceAccount` over-grants Modify yet cannot read creator-only keys | Medium | Suspected issue | unvalidated | suspected defect (Windows preview; not run on Windows) | Phase 4.5 (installer), PHASE-4.5-EARLY-PREVIEW-PLAN | C5 |
| F-201 | Installer workflows use floating `dtolnay/rust-toolchain@master` | Low | Improvement | unvalidated | improvement; touches protected workflow files: **OWNER DECISION REQUIRED** | Phase 4.5 | C5 |
| F-202 | Chart-of-accounts import duplicate check depends on server culture | Low | Improvement | unvalidated | improvement (a latent defect only on non-invariant server cultures) | none found | - |
| F-220 | Min-stock thresholds have no UI; low-stock widget never shows a result | Medium | Confirmed defect | unvalidated | defect (owner-approved feature D-296 P3 delivered with backend + read side only) | D-296 P3, D-300, D-307, D-048; ROADMAP W2-S6 | C6 |
| F-221 | User/membership/role/assignment administration has no UI | **High** | Confirmed defect | validated by V-F-221 (reading): partly correct | **known limitation / unplanned roadmap item, Medium now** (High at Phase 5.3 if still absent), plus a documentation gap (no doc explains how to create a second user) | Recorded in WINDOWS-PREVIEW-2026-12-05.md 8.2 and Revision 4 tracker R4-F14; SRS 4; Phase 4.1 / 4.8 / 5.3 cited; no phase owns it | C6 |
| F-222 | POST /auth/change-password has no screen | Medium | Confirmed defect | unvalidated | defect / unplanned functionality (no roadmap item found by grep) | D-106 only mentions restore effects; Phase 4.1 nearest | C6 |
| F-240 | Company MFA policy not applied to notes/preferences named-company scope | Low | Suspected issue | unvalidated | suspected defect (intent question) | D-167, D-297, D-306; Phase 4.1 / 5.2 | C10 |
| F-310 | Pricing and tax rounding policies diverge on line net; revenue effect Pending | Medium | Confirmed defect (configuration-dependent) | unvalidated | defect (spot-checked, section 3) | D-348, D-351, D-352; OD-8 (DEFAULT); Phase 3.10 / 3.11 | C8 |
| F-311 | No matching tax rule = silently untaxed | Medium | Improvement (owner decision) | unvalidated | improvement needing owner decision (deliberate and unit-tested; tax-compliance policy) **OWNER DECISION REQUIRED** | OD-8; Phase 3.10 tax engine | C8 |
| F-312 | `excludeClosing` drops prior-year closings from opening balances | Medium | Confirmed defect | unvalidated | defect (spot-checked, section 3) | PHASE-3.2C.md:62; Phase 3.2C | C3 |
| F-313 | Statement "agrees with TB" checks are tautological | Low | Improvement | unvalidated | improvement | OD-6 (statements) | C3 |
| F-330 | Year-end closing reversal date unconstrained (double-counted RE, unpostable opening) | High | Confirmed defect | unvalidated | defect (spot-checked, section 3) | Phase 3.2C S3 (year-end close, done); no decision fixes a reversal date | C3 |
| F-331 | "Reverse opening/closing" buttons send no date: always 400 | Medium | Confirmed defect | unvalidated | defect (UI) | Phase 3.2C | C3 (same fix area as F-330) |
| F-332 | Year-end FX check sums foreign amounts only; base residual passes | Medium | Confirmed defect (vs documented fail-closed rule) | unvalidated | defect in the fail-closed guard; FX difference recognition itself is **planned functionality** (Phase 3.18) | PHASE-3.2C.md final review item 6; ROADMAP:609; Phase 3.18 | C3 |
| F-333 | Exchange rates not tied to base currency; base change keeps old rates | Medium | Confirmed defect | unvalidated | defect, limited to companies with no posted history (base change is locked after history, CompanyConfigurationService.cs:382-386); Medium may be high, Low arguable | Phase 3.18 nearest | C2 |
| F-350 | Valuation policy change freezes existing cost positions | Medium | Confirmed defect (missing guard) | unvalidated | defect (missing save-time guard); the conversion itself is **planned functionality** (Phase 3.8D, D-193, D-199; gate closed) | D-017, D-018, D-045, D-193, D-199; Phase 3.8D | C2 |
| F-351 | Stock reversal after an outside journal reversal accepts any later date | Low | Confirmed defect | unvalidated | defect | Phase 3.7C (reversal); PHASE-3.8D transition matrix | C1 |
| F-352 | Cancelled stock-reversal journal still shows the document Reversed | Low | Confirmed defect | unvalidated | defect | Phase 3.7C | C1 |
| F-370 | Journal approval ignores the last editor | Medium | Confirmed defect | unvalidated | **consistency issue, not an SRS violation**: SRS 4 only requires "a different approver when the policy is enabled"; the journal rule (creator or submitter) is the documented 3.2C behaviour (ApprovalPolicyService.cs:353-359 comment, 0009:292). The "never the last editor" wording is in D-158 (cash, 3.14) and D-191 (3.8D), not in a journal decision. Fix needs a company migration. **OWNER DECISION REQUIRED** (approval workflow) | SRS 4; D-066, D-158, D-191 | C4 |
| F-371 | Purchase-order price-setter can approve the order | Medium | Confirmed defect | unvalidated | defect: bypasses the commercial rule the code itself states (creator, last editor, submitter) | D-066, D-158, D-287; Phase 3.15 | C4 |
| F-390 | Stock document / stocktake approval refuses only the submitter | Medium | Suspected issue | unvalidated | suspected (spot-checked facts true); **OWNER DECISION REQUIRED** whether the narrower rule is intended | D-066, D-158; SRS 4 | C4 |
| F-391 | No Hasm.Admin command for Retention / Commercial Approver presets | Low | Confirmed defect (known in phase docs) | unvalidated | defect, partly known limitation (two phase documents record it) | D-080, D-096; Phase 4.1 / 4.6 | C4, C12 |
| F-392 | Offline grants/revokes audited with null actor | Low | Improvement | unvalidated | improvement (documented design) | D-099; Phase 4.1 | C12 |
| F-393 | `identity-audit-report --out` default permissions, silent overwrite | Low | Improvement | unvalidated | improvement | (the file cites "owner decision OD-3" for `identity-tag` binding; ROADMAP OD-3 is the sales-representative model, so this is a different OD-3 or a mis-reference, to be clarified) | C12 |
| F-410 | Windows docs never address ExecutionPolicy / Mark-of-the-Web | High | Confirmed defect (docs/packaging) | unvalidated | defect, **known since PR 280 review L-8** (recorded, never fixed). High is arguable: no data or security impact and a one-line workaround; Medium is defensible | review-records/pr-280-windows-test-package.md L-8; Phase 4.5 | C5 |
| F-411 | Quick start says run setup elevated; API then runs with an admin token | Medium | Confirmed defect | unvalidated | defect (docs vs script) | Phase 4.5 | C5 |
| F-412 | No prerequisite preflight; half-installed state not repeatable | Medium | Confirmed defect (+ improvement) | unvalidated | defect; existing-PostgreSQL preflight is **planned** as a Phase 4.5 early-preview slice | Phase 4.5 note (2026-11-29) | C5 |
| F-413 | API is an unmanaged child process; restart needs every option | Medium | Confirmed defect (+ documented limitation) | unvalidated | known limitation of the preview; Windows Service hosting is **planned** (Phase 4.5 early-preview slice) | Phase 4.5 | C5 |
| F-414 | 7-day test certificate: no renewal, expiry not checked on restart | Medium | Confirmed defect | unvalidated | defect (preview); certificates are **planned** in Phase 4.5 | Phase 4.5 | C5 |
| F-415 | Upgrade runbook treats exit 5 as failure though elevated upgrade always ends in 5 | Medium | Confirmed defect | unvalidated | defect (docs contradiction) | Phase 4.4 / 4.5 | C5 |
| F-416 | Proposal: single .cmd launcher, state file, helper commands | Medium | Improvement | unvalidated | improvement; **umbrella of F-410..F-415**, not an independent defect, should not be counted as a separate Medium issue | Phase 4.5 | C5 |

### Clusters (duplicates and shared root causes)
- **C1 Generic journal endpoints act on automatic stock journals:** F-120, F-351, F-352. One root cause: automatic (Source=2) journal entries and their reversals are not protected from the generic update/reverse/cancel paths, and stock state is derived without re-checking the journal state. One guard design should cover all three. F-120 needs an owner decision (V-F-120).
- **C2 Configuration changes with live balances or positions have no guard:** F-121, F-350, F-333. Same pattern: a master-data or policy save does not check existing cost positions, mapping effects or rates. A fail-closed "refuse when affected positions exist" guard is the common first step (F-121, F-350); F-333 is the pre-history variant.
- **C3 Year-end close and reversal dates:** F-330, F-331, F-332, F-312, with F-313 as the report-check companion. F-330 and F-331 share the reversal-date input: if the server derived or pinned the date for year-end reversals, F-331 would be fixed by the same change. F-312 and F-313 are report-side.
- **C4 Segregation of duties is inconsistent:** F-370 (journals), F-371 (purchase prices), F-390 (stock documents, stocktakes), F-391 (presets not grantable). One owner-level rule ("approver is never creator, last editor or submitter" for every approvable record) would settle F-370 and F-390; F-371 is a defect against the rule that already exists.
- **C5 Windows preview onboarding:** F-410, F-411, F-412, F-413, F-414, F-415, F-416 (umbrella), plus F-200 and F-201. Much of it is planned in Phase 4.5 (Windows Service hosting, PostgreSQL preflight, certificates). F-416 duplicates the scope of F-410..F-415.
- **C6 Approved backends without a reachable UI:** F-220, F-221, F-222, plus F-160 and F-162 (command access). F-221 and F-222 both belong to an identity/access administration UI that no phase owns.
- **C7 Performance and scalability:** F-180, F-181, F-182, F-183, F-184. All map to Phase 5.1 (performance and load validation); none was measured.
- **C8 Tax and pricing:** F-310, F-311.
- **C9 Test coverage:** F-140, F-141, F-142.
- **C10 Authorization edges:** F-100, F-240.
- **C11 Documentation drift:** F-161.
- **C12 Hasm.Admin offline tool:** F-391, F-392, F-393.
- **Duplicates inside the set:** F-416 is an aggregate of F-410..F-415. The documentation gap found by V-F-221 is the same root cause as F-221 and has no new ID. No two files report exactly the same defect.

## 2. Tallies (counted from the files) and discrepancies in AUDIT-SUMMARY.md

### Counts by severity, as claimed in each file
| Set | Files | High | Medium | Low |
|---|---|---|---|---|
| Round 2 (F-100..F-240) | 21 | 1 (F-221) | 11 | 9 |
| Round 3 (F-310..F-416) | 24 | 2 (F-330, F-410) | **16** | **6** |
| All findings | 45 | 3 | 27 | 15 |
| All findings after V-F-221 (F-221 High to Medium) | 45 | **2** | **28** | 15 |

Round 3 Medium (16): F-310, F-311, F-312, F-331, F-332, F-333, F-350, F-370, F-371, F-390, F-411, F-412, F-413, F-414, F-415, F-416. Round 3 Low (6): F-313, F-351, F-352, F-391, F-392, F-393.

### Counts by class, as claimed in each file
| Set | Confirmed defect | Suspected issue | Improvement |
|---|---|---|---|
| Round 2 | 8 (F-120, F-121, F-160, F-161, F-180, F-220, F-221, F-222) | 5 (F-100, F-181, F-182, F-200, F-240) | 8 (F-140, F-141, F-142, F-162, F-183, F-184, F-201, F-202) |
| Round 3 | 18 (F-310, F-312, F-330, F-331, F-332, F-333, F-350, F-351, F-352, F-370, F-371, F-391, F-410, F-411, F-412, F-413, F-414, F-415) | 1 (F-390) | 5 (F-311, F-313, F-392, F-393, F-416) |
| All | 26 | 6 | 13 |

Validation files: 3 (V-F-120, V-F-121, V-F-221). 42 of the 45 findings are unvalidated.

### Corrected classification (this consolidation, section 1)
Not a count to replace the auditors' one, but the effect of the evidence: F-120 becomes known limitation plus a narrower defect; F-221 becomes known limitation (Medium); F-370 becomes a consistency issue needing an owner decision; F-413 becomes a known limitation; F-416 is not an independent issue; F-180 to F-184 are Phase 5.1 performance items; F-332, F-350, F-412, F-414 contain a defect, but the larger capability is planned (Phase 3.18, 3.8D, 4.5).

### Discrepancies found in AUDIT-SUMMARY.md
1. **F-221 index row (line 13) still says High / Confirmed defect.** V-F-221 corrects it to Medium (known limitation, High at Phase 5.3 if still absent). The validation section (line 64) says the row is superseded, but the row itself was not changed and still heads the index.
2. **"Round 3 final tally" (line 96) says 2 High, 15 Medium, 7 Low.** The files give 2 High, **16 Medium, 6 Low** (total 24 is right). The likely cause: F-350 (Medium) was appended after the table and counted as Low, or the Low rows F-351/F-352 were added to the earlier count of 5.
3. **F-350, F-351, F-352 rows (lines 92-94) are cut off from the Round 3 table** by two blank lines. In rendered Markdown they appear as stray text, not table rows, and they are out of severity order.
4. **Round 2 line 57 "F-221 High first"** is superseded by V-F-221 and was not annotated.
5. **"Outcome" (line 48) says "No Confirmed defect and no Suspected issue was recorded in this run"** and lists areas 2, 3 and 5 as not examined. This is round 1 text. The index above it already contains round 2 confirmed defects in those areas, so read without the round labels it contradicts the index. It needs a "Round 1 only" label.
6. **Line 56 "Not examined: ... tax-rule correctness"** is superseded by round 3 (F-310, F-311), and "`Hasm.Admin` tool" by F-391..F-393. Not annotated.
7. **The Round 3 tally gives no class breakdown.** The files give 18 confirmed, 1 suspected, 5 improvement.
8. **Index vs file wording:** F-310 index "Confirmed (certain settings)" vs file "Confirmed defect (configuration-dependent)" (same meaning). F-412 and F-413 files carry mixed classes ("with Improvement opportunity", "with documented limitation") that the index reduces to "Confirmed defect". F-416's file says Medium is an "aggregate", yet the tally counts it as a separate Medium.
9. **No overall total** across rounds appears anywhere: 45 findings (3 High as filed, 2 after validation; 27 / 28 Medium; 15 Low).
10. **The cross-cutting themes (line 97)** omit F-391 from theme (1) and F-313 from theme (4), and have no theme for the reachability gaps (F-220, F-221, F-222).

## 3. Spot-checks of the highest-severity findings (re-read at the working tree of this branch)

| ID | What was re-read | Result |
|---|---|---|
| F-330 | `FiscalYearClosingService.cs:470-485` (`ReverseClosingAsync`), `JournalService.cs:500-508` (`ReverseAsync`), `0009_company_gl_completion.sql:430-441` (P&L function), `:470-488` (balance-sheet function), `:578-597` (posting trigger), grep of all company migrations for a reversal-date rule | **Supported.** The service passes the caller's date through, with only "required". The kind-3 trigger checks only that openings are reversed. The balance-sheet function counts status 4 and 5 entries `<= p_end`, so a reversed closing still counts, and a next-year reversal falls outside. No reversal-date rule was found in any company migration. Not verified: steps 4-5 of the worked example (regenerating a second closing after the first is reversed) were not traced through the preview code. |
| F-410 | Grep of all `*.md`, `*.ps1`, `*.cmd`, `*.yml` outside the findings folder for ExecutionPolicy / Unblock-File / Mark-of-the-Web; `docs/review-records/pr-280-windows-test-package.md` | **Supported.** No Windows-preview doc or script mentions it. Only the two Windows workflows (Bypass) and unrelated "execution policy" decision text match. L-8 is recorded as open since the PR 280 review. Not verified: the owner's Preview 16 experience. The severity (High) is debatable, see section 1. |
| F-371 | `PurchaseDocumentService.cs` (all `UPDATE` statements, lines 191, 257), `CommercialDocumentService.cs:560-575` | **Supported.** The purchase header and price updates stamp `PH.UpdatedBy` only. Nothing in the file sets the commercial `LastEditedBy`. Approval compares against creator, last editor and submitter, and re-quotes from the sealed prices. Not verified: the 0029 DB guard text, and whether `PurchaseGate` maps approve to `PurchasingUpdate` as claimed. |
| F-370 | `ApprovalPolicyService.cs:353-359`, `0009:285-295`, DECISIONS grep "last editor", SRS section 4 | **Facts supported; classification questioned.** Creator and submitter are refused, and the last editor is not. The journal table has no last-editor column (grep of `JournalService.cs`), so a migration is needed. However, the SRS requires only a different approver, and the "last editor" rule is in D-158 (cash) and D-191 (3.8D), not in a journal decision. So this is a consistency issue for the owner, not a confirmed defect. |
| F-310 | `CommercialDocumentService.cs:484-496`, `TaxEngine.cs:44-50, 125-131`, `CommercialRevenueAccountingEffect.cs:136-139` | **Supported.** The stored line net comes from pricing. The tax engine recomputes `qty x NetUnitPrice` with its own mode and decimals (HalfEven possible). The header totals come from the tax snapshot. The revenue effect fails when `t.Net != net`. Not verified: the claim that the two policies are validated independently (`TaxConfigService.cs:493-495`, `PricingConfigService.cs:101-102`) was not re-read. |
| F-312 | `LedgerReportService.cs:92-122` | **Supported.** The `excludeClosing` filter applies to every entry `<= @to`, including those before `@from` that feed the opening column. Carryforward opening entries are also excluded, so P&L accounts open with the prior years' cumulative balance and equity misses the closed result. The worked numbers were not recomputed. |
| F-332 | `FiscalYearClosingService.cs:195-219` | **Supported.** The `foreign_currency_balances` check groups by account and line currency and tests only `SUM(Debit - Credit)` of the line columns, never the base columns. Not verified: that `JL.Debit/JL.Credit` are line-currency amounts (the finding cites `CompanySchema.LedgerJournal.cs:73,75`; not re-read). |
| F-333 | `CompanyConfigurationService.cs:378-388`, grep for rate references in that file | **Supported, with a narrower scope.** A base change is gated only by the financial-history probe, and the file does not reference exchange rates (0 matches). Because the probe locks the base once history exists, the exposure is limited to setup before the first posting. The severity may be overstated. |
| F-350 | `InventoryCostingService.cs:204-224`, `CompanyInventoryService.cs:150-160`, DECISIONS D-193/D-199 | **Supported.** The position load refuses `valuation_method_changed` whatever the quantity, and the default-valuation save checks only "unchanged" and the revision. The refusal is a deliberate safeguard, and the method conversion is owner-gated (D-193, D-199). The defect is the missing save-time guard. Not verified: the group update path (`:412-440`) and the reversal path (`:482`). |
| F-390 | `StockDocumentService.cs:380-383`, `StocktakeService.cs:483-486`, `PermissionCatalog.cs:445-449` | **Facts supported.** Both refuse only `SubmittedBy == actor`. The Company Administrator preset's exclusion list does not exclude the stock approval codes. Whether this is intended stays an owner question, so the class stays Suspected. |
| F-160 (extra) | `quickAccess/model.ts:11`, `commands/registry.ts:32`, `go.*` ids in `commands/*.ts` | **Supported.** The pin regex has no hyphen. 20 of 47 distinct `go.*` ids contain a hyphen (the finding says 20 of 35 navigation commands; the 47 includes other command files). |

Not spot-checked (could not be verified within this budget): F-120 and F-121 beyond their V files, F-100, F-140 to F-142, F-161, F-162, F-180 to F-184, F-200 to F-202, F-220, F-222, F-240, F-311, F-313, F-331, F-351, F-352, F-391 to F-393, F-411 to F-416. No finding was found to be wrong on its facts. The classification and severity of F-370, F-333, F-410 and F-416 look weaker than filed (see above).

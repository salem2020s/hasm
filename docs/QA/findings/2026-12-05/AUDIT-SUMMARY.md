# Read-only quality audit 2026-12-05 — findings index

- Branch: `audit/weekly-budget-2026-12-05` (base: `origin/main` 3dfb0f15bc244dc202b387bff3e3d8ab585c56a0)
- Authorized by the owner with the remaining weekly allowance. READ-ONLY: no production code, migration, test, CI/workflow, handover or lock changes; no PR merges; no owner decisions approved.
- Status of every finding is **unvalidated** until the next development session re-verifies it, de-duplicates it and decides whether to add it to the roadmap.
- Classification: **Confirmed defect** (reproduced from code/evidence), **Suspected issue** (plausible, not proven), **Improvement** (no defect).
- Severity scale: Critical, High, Medium, Low (repository scale).
- Each finding: one file `F-<nnn>-<slug>.md` in this folder.

> **CORRECTED TOTALS (authoritative: `remediation/CONSOLIDATION.md`):** 45 findings (round 2: 21, round 3: 24) + 3 validation files. As filed 3 High / 27 Medium / 15 Low; after V-F-221 lowers F-221 to Medium: **2 High / 28 Medium / 15 Low**. By class: 26 confirmed defects (incl. docs drift), 6 suspected issues, 13 improvements. Only F-120, F-121, F-221 have a validation report (reading only, no tests run); the other 42 are unvalidated. Per-finding corrected classification, cross-references to roadmap/SRS/decisions and root-cause clusters are in CONSOLIDATION.md. Round-2 and round-3 tables below are kept as filed; where they differ, CONSOLIDATION.md wins. The "Round 3 findings" table originally listed F-411..F-416 etc. without a "Known limitation / planned" annotation: see CONSOLIDATION.md (F-413 known preview limitation, Windows Service planned in Phase 4.5; F-332 FX differences Phase 3.18; F-350 Phase 3.8D; F-370 is a consistency question, not an SRS violation; F-416 is a proposal that bundles F-410..F-415 and should not be counted as a separate defect).

## Index
| ID | Severity | Class | Area | Title | Owner approval needed |
|---|---|---|---|---|---|
| F-221 | Medium (was High; lowered by V-F-221, reading only) | Known deferred limitation + doc gap | 4 reachability | User/membership/role/assignment administration has no UI or api-client functions | see file |
| F-120 | Medium | Confirmed defect | 1 accounting | Automatic stock journals editable through generic journal update | see file |
| F-121 | Medium | Confirmed defect | 1 inventory | Item group / group inventory-account change while stock on hand splits value across GL accounts | yes for a reclassification journal; refusal needs none |
| F-160 | Medium | Confirmed defect | 3 Rev 5 | Pinned-command id regex rejects hyphens: 20 of 35 navigation commands cannot be pinned (quickAccess/model.ts:11 vs registry.ts:32) | no |
| F-220 | Medium | Confirmed defect | 4 reachability | Min-stock thresholds have no UI; low-stock widget can never show a result | see file |
| F-222 | Medium | Confirmed defect | 4 reachability | POST /auth/change-password has no screen | see file |
| F-180 | Medium | Confirmed defect | 5 performance | Unpaged full-collection endpoints used to look up one record | see file |
| F-181 | Medium | Suspected | 5 performance | Import apply: up to 50,000 rows, one audit event each, one transaction holding audit-stream lock | see file |
| F-182 | Medium | Suspected | 5 performance | Ledger report SQL rescans the whole posted ledger per page | see file |
| F-200 | Medium | Suspected | 6 Windows | `-ServiceAccount` over-grants Modify on all work dirs yet cannot read creator-only keys | see file |
| F-140 | Medium | Improvement | 2 tests | Real-backend E2E lacks posting/close/attachment/backup flows | no |
| F-141 | Medium | Improvement | 2 tests | Attachment retention/legal-hold/removal have no concurrency tests | no |
| F-100 | Low | Suspected | 8 security | Stock document by id: 403 vs 404 existence oracle | see file |
| F-240 | Low | Suspected | 8 security | Company MFA policy not applied to notes/preferences named-company scope | see file |
| F-161 | Low | Confirmed (docs drift) | 7 docs | Revision 6 tracker says pilot unmerged; on main via PR 522; PR 522/523 absent from handoff docs | no |
| F-142 | Low | Improvement | 2 tests | Permission matrix covers only mutating routes; stale stock-route exclusion | no |
| F-162 | Low | Improvement | 3 Rev 5 | Command palette lacks "My notes" and "Security" commands | no |
| F-183 | Low | Improvement | 5 performance | Company-wide exclusive advisory lock serialises stock posting | see file |
| F-184 | Low | Improvement | 5 performance | count(*) OVER() and leading-wildcard ILIKE without index on transaction lists | see file |
| F-201 | Low | Improvement | 6 Windows | Installer workflows use floating `dtolnay/rust-toolchain@master` | yes (workflow files are protected) |
| F-202 | Low | Improvement | 6 Windows | Chart-of-accounts import duplicate check depends on server culture | no |

## Candidates examined and discarded (do not re-investigate)
- Heuristic scan "company endpoint handlers without `ResolveActor`" (101 hits): FALSE POSITIVE. Handlers such as `JournalEndpoints.Post/Submit/Reverse` delegate through a local `Run(...)` helper that calls `AccessEndpoints.ResolveActor` and reads `If-Match` (JournalEndpoints.cs ~L126-L140). Pattern used across the Company endpoints; a per-file check is still worthwhile for files with no `Run` helper.

## Coverage log (checked at base 3dfb0f15; no defect found in these checks)
| Area | Check performed (read-only) | Result |
|---|---|---|
| 8 Security / isolation | Every `src/backend/Hasm.Api/Company/*.cs` file with Map* routes also contains `RequireAuthorization` and `AccessEndpoints.ResolveActor`; no `AllowAnonymous` anywhere in `Hasm.Api`. | No finding. Limit: this proves presence per file, not per handler or per permission; permission codes are evaluated in services (not reviewed here). |
| 1 Accounting integrity | `0008_company_general_ledger.sql` enforces base-currency balance (L531), posted/reversed/cancelled entry immutability (L609-L621) and numbering immutability with DEFERRABLE constraint triggers. | Enforced in the database, not only in services. No contradiction found. |
| 4 Accessibility of features | Each of the 34 `/api/v1/company/*` route groups is referenced by at least one non-test file under `src/frontend`. | No orphan group. Limit: a reference is not proof of a reachable screen. |
| 6 Windows | `scripts/windows-preview/upgrade-hasm.ps1` / `setup-test-environment.ps1` read: backup + mandatory restore verification, STOP RULE before modification, DPAPI-protected runtime password, name-constrained test CA, secrets read as SecureString. | No defect found. Observation (not a defect, documented in the script L711-L712): `pg_dumpall --globals-only --no-role-passwords` means roles are not part of the backup, so a database restore onto a NEW PostgreSQL instance needs the runtime role recreated by setup first. Native Windows 11 install remains NOT VERIFIED (see handover). |
| 7 Docs vs implementation | Migration heads: company 0053 and system 0044 match the handover; `backend.yml` registry total 2464 matches the handover. | Consistent. |

## Outcome (round 1, SUPERSEDED by rounds 2-3 below)
No Confirmed defect and no Suspected issue was recorded in this run. The audit was stopped by the allowance budget; areas 2 (test coverage), 3 (Revisions 4/5/6 completeness), 5 (performance) and the permission-code level of area 8 were NOT examined. Suggested first targets for a next audit session:
1. Permission-code coverage: every service method that mutates data calls `PermissionCatalog` check (grep each `*ManagementService` public async method).
2. Revision 6: compare `messages.de.pilot.ts` key set to `messages.base.ts` and confirm the unbundled German pack cannot be selected in production.
3. Performance: list endpoints without pagination (`messages.pagination.ts` exists; check each `MapGet("")` handler for a page/limit parameter).

## Round 2 outcome (eight parallel read-only audit agents, all completed)
21 findings: 1 High, 11 Medium, 9 Low (8 confirmed defects incl. 1 docs drift, 5 suspected issues, 8 improvements). NONE validated by the next development session yet; no tests, builds or benchmarks were run by the auditors.
Examined and clean (per agent reports): company DB routing from server-side session only; session/token/CSRF/CORS/throttling; attachments, imports (zip-slip, size), backup restore; audit-log chain; period checks, rounding, numbering concurrency and tracking-flag locks on stock; Tauri config/CSP; backend defaults; field markup and Revision 6 German pack gating (`de` unbundled); AR/EN key parity; palette/menu/route parity; indexes on key ledger columns; report export caps.
Not examined: `Hasm.Admin` tool, `Reporting/Statements.cs` SQL, party/item list N+1 beyond grep, tax-rule correctness, flow-mode policies, deeper per-method permission-code review.
Next session: see remediation/NEXT-SESSION-EXECUTION-PLAN.md (this round-2 line about F-221 being High first is superseded by V-F-221). F-201 touches protected workflow files: owner instruction required.

## Validation of earlier findings (round 3; separate files `V-F-<id>-validation.md`)
| Finding | Verdict | Severity after validation | Key correction |
|---|---|---|---|
| F-120 | Partly correct | Medium (unchanged) | Reachable via the real API with `company.journal.update/submit/post`. But editing automatic stock journals is a RECORDED deliberate behaviour (PHASE-3.13-S4D3-5-IMPLEMENTATION-PLAN plan item 10 rejected refusing it as a workflow change; D-421 plans detection for commercial COGS only). Additional aggravation: the negative-stock obligation account guard (0020:479-489, R9) only refuses Source=1 entries, so an edited automatic (Source=2) draft can move lines onto it. Owner approval needed to change. |
| F-121 | Confirmed defect | Medium (unchanged) | Third trigger found: reparenting an item group (`company.itemgroups.update`). No decision/roadmap item covers it. Fail-closed refusal can go under D-048 (record it); automatic reclassification needs the owner. |
| F-221 | Partly correct (known, deferred limitation + documentation gap) | Medium now; High at Phase 5.3 if still absent | Already recorded in WINDOWS-PREVIEW-2026-12-05.md 8.2 and Revision 4 tracker R4-F14; no roadmap phase owns it; SRS names no admin screen. `Hasm.Admin` cannot create a second user, so the owner must use the HTTP API sequence documented in V-F-221-validation.md. The index row above (High) is superseded by this validation. |

## Round 3 findings (F-300 and up; confirm each file for evidence, worked numeric examples and owner-approval flags)
| ID | Severity | Class | Area | Title |
|---|---|---|---|---|
| F-330 | High | Confirmed defect | Fiscal close | A year-end closing reversal can be dated in the next year (and any reversal before its original): retained earnings double-counted, opening entry unbalanced and unpostable; a reversal cannot itself be reversed |
| F-410 | High | Confirmed defect | Windows | No doc/script/package mentions ExecutionPolicy, Unblock-File or Mark-of-the-Web: first command fails on default Windows 11 (owner hit this on Preview 16); previously flagged as L-8 in PR 280 review and never fixed; CI uses Bypass so path untested |
| F-310 | Medium | Confirmed (certain settings) | Tax | Line net rounded twice under two separately configured policies (pricing vs tax engine); header total vs lines mismatch; revenue effect stuck Pending `accounting_snapshot_not_representable`, blocking period close |
| F-311 | Medium | Improvement (owner decision) | Tax | No matching tax rule = silently untaxed (expired/not-yet-valid/other doc type/class mismatch); recognition accepts untaxed snapshot |
| F-312 | Medium | Confirmed defect | Reporting | `excludeClosing` removes closing entries of every year incl. those before the report start: wrong opening balances in year-2 trial balance/GL (totals still balance) |
| F-331 | Medium | Confirmed defect | Fiscal close UI | "Reverse opening/closing" buttons send no entry date; server requires one: always 400 |
| F-332 | Medium | Confirmed defect | Fiscal close / FX | Year-end foreign-currency check only sums foreign amounts: base-currency exchange differences pass unnoticed and carry into next year |
| F-333 | Medium | Confirmed defect | FX | Exchange rates not tied to the base currency they were quoted against; base-currency change keeps old rates |
| F-370 | Medium | Confirmed defect | Segregation of duties | Journal approval ignores last editor (ApprovalPolicyService.cs:359; trigger 0009:292 year-end only); fix needs company migration |
| F-371 | Medium | Confirmed defect | Segregation of duties | Purchase order price-setter can approve it (SetPricesAsync/SaveHeaderAsync never update last_edited_by); purchase orders are live |
| F-390 | Medium | Suspected issue | Segregation of duties | Stock document/stocktake approve/reject refuse only the submitter; Company Administrator preset holds approve+post+reverse; owner decision |
| F-411 | Medium | Confirmed defect | Windows | Quick start tells owner to run setup elevated; setup has no elevation check, API starts with admin token (upgrade script forbids that) |
| F-412 | Medium | Confirmed defect | Windows | No prerequisite preflight; role created before failure points; no cleanup tool; half-install not repeatable |
| F-413 | Medium | Confirmed defect | Windows | API is an unmanaged child process (dies on reboot/closed shell); restart needs every option retyped; no state file |
| F-414 | Medium | Confirmed defect | Windows | 7-day test certificate: no renewal mode; restart checks existence not expiry |
| F-415 | Medium | Confirmed defect | Windows docs | Runbook treats exit 5 as failure/rollback while elevated upgrade always ends in exit 5 by design |
| F-416 | Medium | Improvement | Windows | Proposed hasm-preview.cmd launcher (per-process bypass + hash check), state file, check/setup/start/stop/status/renew-cert/cleanup/upgrade helpers |
| F-313 | Low | Improvement | Reporting | Statements' "agrees with trial balance" checks compare figures from the same query; comparative balance sheet equation never checked |
| F-391 | Low | Confirmed defect | Admin | No Hasm.Admin command for Retention Approver / Commercial Approver presets: retention approve/revoke and legal-hold release unreachable in production |
| F-392 | Low | Improvement | Admin | Offline grants/revokes audited with null actor/no operator |
| F-393 | Low | Improvement | Admin | `identity-audit-report --out` writes identities with default permissions, silent overwrite |
| F-350 | Medium | Confirmed defect | Inventory valuation | Valuation policy change (company default, group method/parent, item group) saved with no check for existing cost positions; afterwards every movement on old positions fails `valuation_method_changed` (even empty ones), incl. reversal of earlier issues; message only says "reload" |
| F-351 | Low | Confirmed defect | Inventory | Stock reversal after the automatic journal was already reversed via generic journal reversal accepts any later date (no same-period rule): close check shows an uncorrectable difference (also stocktake adjustment reversals) |
| F-352 | Low | Confirmed defect | Inventory | Draft reversal journal created by a stock reversal can be cancelled via generic journal cancel; stock doc stays "Reversed", GL 35.00 vs cost ledger 120.00 in the example; "failed accounting" check does not fire |

Round 3 tally (corrected by remediation/CONSOLIDATION.md): 24 new findings = 2 High, 16 Medium, 6 Low; plus 3 validation files (V-F-120, V-F-121, V-F-221).
Cross-cutting themes for the next session: (1) segregation of duties is inconsistent across document types (F-370, F-371, F-390 vs journals/commercial); (2) generic journal endpoints can alter or cancel automatic stock journals (F-120, F-352, F-351); (3) configuration changes with live balances have no guard (F-121, F-333, F-350); (4) year-end/reversal date rules are unconstrained (F-330, F-331, F-332, F-312); (5) Windows preview onboarding friction (F-410..F-416).

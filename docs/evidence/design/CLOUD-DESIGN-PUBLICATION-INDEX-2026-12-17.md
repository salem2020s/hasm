# Cloud design publication index (2026-12-17)

Docs only. Cloud writes nothing to `feature/batch-1-2-cloud`; Local copies files from the branches below (copy files only, never merge review branches). Every statement is source-level; no implementation, screenshot, geometry or native evidence exists, so design gate G1 stays OPEN for all items.

## 0. OWNER DECISION 2026-12-17 (frontend implementation ownership transfer; supersedes section 3 item 1)

The owner approved `CODEX-RECONCILIATION-AND-TRANSFER-PROPOSAL.md` at `claude/codex-reconciliation` @ f3e0b1339e49a03f1deb741feb49a29999588f58, within its defined scope and restrictions.

- Claude Local is the SOLE implementation owner of the former UI-MOD-BATCH-1 reserved frontend files. The obsolete Codex implementation reservations are released (UI-MOD-BATCH-1 row, Wave 3 row; the branches `codex/ui-modernization` and `codex/ui-mod-wave3` no longer exist on origin and their work is merged).
- Unchanged: all approved Codex design standards, design-fidelity requirements (DOD, G1..G8, geometry/visual tests, RTL/LTR), protected-file restrictions, owner-reserved decisions and the D-214/D-254/D-569 gates.
- Cloud: UI/UX design, design specifications, independent visual-fidelity audits. Local: all programming, implementation reviews, corrections, integration. Cloud does not write to the integration branch; Local records this decision and the released reservations in `docs/COORDINATION.md`.

Effect on the held work packages: the reservation is no longer a blocker for C1-C6 and C9a. Each package stays subject to its OTHER gates (ship gates, independent design-fidelity review of the visual component, backend requests, owner decisions in section 3 items 2-7) and to the merge order and preconditions of the transfer proposal (`messages*.ts` catalog merge before any `screenRegistry.tsx` row; reserved shell/`packages/ui` edits only with the fidelity guardrails and a Cloud fidelity audit with screenshots). Gate G1 stays open until screenshots and implementation exist.

## 1. Clearances: latest revision, reviews, release status

| Item | Latest revision (branch @ head) | Reviews (branch @ head) | Verdict | Releasable to Local now (new files only) | Held |
|---|---|---|---|---|---|
| C3 entity pickers | `claude/design-clearance-4b` @ 813992b0222f (rev 3) | `claude/c34-review` @ 950d491635ca; `claude/c34-delta-review` @ 09752741bb3e | APPROVE (rev 2 delta; rev 3 fixes 3 Lows, not re-reviewed) | WP-C3-1 | WP-C3-2..5 |
| C4 allocation panel host | same branch | same | APPROVE | WP-C4-1 (export line held), WP-C4-2 | WP-C4-3..5 (gate G-A..G-F) |
| C5 cheques | `claude/design-clearance-c5b` @ 72a0fde24692 (rev 2) | `claude/c5-review` @ 388a000b492c; `claude/c5-delta-review` @ b21a7f9e44bb | APPROVE (2 Medium N-1/N-2 go into WP-C5-5 addendum) | WP-C5-1 (after C5-W1 registered, plus endorsed fixture), WP-C5-2, WP-C5-4 file creation | WP-C5-3 (after R-C5-5 and N-1/N-2/L-9/L-10 criteria), WP-C5-5 (G-A..G-K) |
| C6 report/print designers | `claude/design-clearance-c6b` @ b816aa374a4a (rev 2) | `claude/c6-review` @ 97267bfa22f5; `claude/c6-delta-review` @ 997200648439 | APPROVE for WP-C6-1..3 only (2 Low: L-N1, L-N2 open) | WP-C6-1, WP-C6-2, WP-C6-3 | WP-C6-4..7 (WP-C6-6 blocked on R-C6-7) |
| C9-a roles and access | `claude/design-clearance-c9ab` @ 39414199a771 (rev 2) | `claude/c9a-review` @ 6a9a4d54f8db; `claude/c9a-delta-review` @ 73d73dbb3e37 | APPROVE (1 Medium D-M1, 6 Low open) | WP-C9a-1 (path guard must check GUID ids and approvalRequestId, refuse %2e%2e and `?`, one negative test each), WP-C9a-2, WP-C9a-3 as unmounted page once CT-2-UI relation is recorded in COORDINATION | WP-C9a-4..6 |
| C1/C2 | merged earlier (rev 3, fc05fa42d13a) | docs/review-records/design-clearance-c1-c2-* | APPROVE | see earlier register | `messages.ts`/`screenRegistry.tsx` rows held by UI-MOD-BATCH-1 |

Open Lows/Mediums for the authors to fold into the next revision (non-blocking): C6 L-N1 ("preview" wording in 1B/DS-10), L-N2 (confirm on reprint); C9a D-M1, L-D2..L-D7; C5 N-1, N-2, L-9..L-12.

## 2. Analyses

| Document | Branch @ head |
|---|---|
| Codex reconciliation and ownership-transfer proposal | `claude/codex-reconciliation` @ f3e0b1339e49 |
| C5-C9 backend reconciliation | `claude/design-c5-c9-recon` @ 73526880ba55 |
| C10 design-fidelity assessment (11 defects, 0 Critical/High) | `claude/design-c10-fidelity` @ 658ff1b1e8f9 |
| Q-H2 archive/RP-11/RP-12 review (APPROVE) | `claude/qh2-review-a` @ 684ea8b6127f |
| HYG9 deletion register review (REQUEST-CHANGES, 3 High) | `claude/qh2-review-b` @ ed1e04c4e912 |

## 3. Consolidated owner questions (one package; recommendation first; none is decided by Cloud)

1. **[DECIDED, see section 0] UI-MOD-BATCH-1 reservation.** Evidence: Codex has no commits after 2026-12-14, no open PR, out of usage until 2026-12-19; `codex/ui-modernization` and `codex/ui-mod-wave3` no longer exist on origin; all Codex implementation is merged (#744, #756, #775, #808). Recommended: release the reservation to Local as sole implementer; Cloud stays design authority and fidelity reviewer. Fallback: release only `messages*.ts`, `screenRegistry.tsx`, `kit/**` and `lw/index.ts`, keep shell/`packages/ui`/`app.css` reserved. Detail: `CODEX-RECONCILIATION-AND-TRANSFER-PROPOSAL.md`.
2. **C10 OQ-C10-1:** F-4 list placement and the "Reference" column differ from the reference (accept deviation or correct).
3. **C5:** OQ-C5-1 who holds `cheques.view`/`register`/`transition` and `receivables.view` (no preset today); OQ-C5-2 wording of the outgoing "collected" state; OQ-C5-3 0083/0084 state set; OQ-C5-4 approval step for transitions (Q-CASH-007).
4. **C6:** OQ-C6-1 preset grants for report designer and print codes (print API is enabled but no preset grants it); OQ-C6-2 Q-C6 (`company.printtemplates.design` is a write permission, harness allowlist); OQ-C6-4 audit event-id allocation. (OQ-C6-3 withdrawn: 0075 and 0077 are already authorized; only production activation stays reserved.)
5. **C9a OQ-1:** keep presets unchanged (recommended; no UI change either way).
6. **C4 OQ-1:** which document types are allocatable (accounting/approval decision; panel stays data-less until then).
7. Carried over, unchanged: HYG6/HYG9 deletion groups (see review B; none authorized), Q-C4 protected package, vite lockfile PR, Q-L2 tick-driver activation, PostgreSQL template-database revival.

## 4. Backend/contract requests raised (for Local; none blocks the released packages)

R-C3-1..4, R-C4-1, R-C5-1..7, R-C6-1..7, R-C9a-1..3 (see each clearance). Stale contract headers: print-templates already WIRED; allocation and inter-branch status lines (R-C4-4/C34-DOC); `docs/api-reference/company/access.md` citations are correct (R-C9a-4 withdrawn).

## 5. Registration needed in COORDINATION (Local writes)

C3-CLEARED, C3-R1/R2, C4-CLEARED, C4-R1, C4-GATE, C5-W1 (before WP-C5-1; two exact paths per the delta review), CT-2-UI relation for C9a, C6 rows. Stale rows to correct: UI-MOD-BATCH-1 and Wave 3 (merged), RM-8-READY and backlog C10 (`codex/ui-f1-f6` is merged), REMEDIATION-ROADMAP.md:296 DF-06, known-gaps.json DF-03/DF-06 text.

## 6. Update (later 2026-12-17): clearances C7, C8, C9b, C9c, C11, C35 and the full design queue

Full remaining design queue: `claude/design-gap-analysis` @ 7ae47006cd60 (`DESIGN-QUEUE-FULL-ROADMAP.md`, C11-C35 ranked, 12 fidelity audits A1-A12). Copy files only; never merge review branches.

| Item | Latest revision (branch @ head) | Latest review (branch @ head) | Verdict | Releasable now (new files only; each after its `<id>-W1` row is registered where the clearance says so) |
|---|---|---|---|---|
| C7 purchasing and sales | `claude/design-clearance-c7c` @ 7339f0af1c41 (rev 3) | `claude/c7-confirm-review` @ fce8cdff61b9 (earlier: c7-review 6dfcb1cd1623, c7-delta-review 872ad4f66420) | APPROVE (1 Low N-7: reword grni_identity_broken banner before WP-C7-3) | WP-C7-1, WP-C7-2a, WP-C7-2b (saveSequence, refusal map) | WP-C7-3 (G-C + N-7), 4, 5, 6, 7 |
| C8 exchange rates / FX | `claude/design-clearance-c8c` @ e127d75a7aa1 (rev 3) | `claude/c8-confirm-review` @ 32129fc3d (earlier: c8-review 7c9ddc0441ca, c8-delta-review 674d155364fa) | APPROVE | WP-C8-1 (brief binds A2, A6, A8, N-1 formatDateOnly), WP-C8-2, WP-C8-3 (unwired), WP-C8-4 | WP-C8-5 (G-A..G-J), WP-C8-6 (HELD-1/2, D-214, Q-C8-7) |
| C9b security notices + C9c migration wizard template step | `claude/design-clearance-c9bcb` @ 1fbd8f764db3 (rev 2) | `claude/c9bc-delta-review` @ 29dc59350871 (earlier: c9bc-review ca4c0e6a9) | APPROVE both (5 Low) | WP-C9b-1/2, WP-C9c-1/2; WP-C9b-3 and WP-C9c-3 (unregistered catalog files) may start | WP-C9b-4..8, WP-C9c-4..6 |
| C11 tracking reassignment, expiry correction, minimum stock | `claude/design-clearance-c11b` @ 715dd3f0c71e (rev 2) | `claude/c11-delta-review` @ c90fe58f76a9 (earlier: c11-review ec7b8f19d6d7) | APPROVE (4 Low go into the WP-C11-3 addendum) | WP-C11-1 (14 functions), WP-C11-2 (incl. quantityGuard, no offsetPager) | WP-C11-3 (Cloud addendum + row C11-SCREENS), 4 (G-4), 5 (G-2..G-7) |
| C35 shared gated-panel catalogue | `claude/design-clearance-c35` @ aef0b89935f0 (rev 1; rev 2 in progress) | `claude/c35-review` @ e65aa64c800d | REQUEST-CHANGES (1 High, 6 Medium) | only `messages.gate.ts` creation for undisputed states G1, G2, G3, G5, G6 (held file) | WP-C35-1 until rev 2 passes delta review; WP-C35-3..5 |
| C16 recurring schedules, C34 report center + C14 open-items export | authors in progress | not yet reviewed | n/a | none | all |

Updates to section 3 (owner questions): C11 adds OQ-C11-1 (grants for the eight tracking codes; two approvers suffice), OQ-C11-3 (screen 1 inert until the tracked-posting gate is activated); C8 Q-C8-1..7 (Q-C8-6: D-637 vs D-646 FX-2/D-649, narrowed to accounts no contractual fact covers); C7 OQ-C7-1 (D-214 and type registration), OQ-C7-2 (permission holders), OQ-C7-3 (lot read for sales users), OQ-C7-4 (sales-return expiry), OQ-C7-6 (trigger wording); C9b OQ-C9b-1 (mark-read and badge together once V-40); C9c OQ-C9c-1 (financial opening-data templates before R5-OD3..OD5: recommended no; permission long term). OQ-C6-3 and the Q-FX-001/Q-FX-008 questions are NOT open (already decided).
Design gate G1 remains OPEN for every item: no implementation or screenshots exist.

## 7. Update (later 2026-12-17): C35 and C34 approved; C16, C31 in revision

| Item | Latest revision | Latest review | Verdict | Releasable now (new files only) | Held |
|---|---|---|---|---|---|
| C35 shared gated panel | `claude/design-clearance-c35c` @ b3f0844fb125 (rev 3) | `claude/c35-confirm-review` @ 72b87079ca76 (earlier: c35-review e65aa64c800d, c35-delta-review 5ae1c7f38fc2) | APPROVE (1 Low C-L1: "nine" licence codes is ten; WP-C35-1 status cell should read RELEASABLE) | WP-C35-1 (`gate/gateState.ts` + test, ten G16 codes), WP-C35-2 (`messages.gate.ts` + test; registration held) | WP-C35-3/4/5; Arabic editorial review R-C35-6 before catalogue merge; design gate open (no reference image) |
| C34 Report Center launcher + C14 open-items export | `claude/design-clearance-c34b` @ abb9019b224e (rev 2) | `claude/c34-delta-review-2` @ a9d510f585f0 (earlier: c34-review-2 305d41a81917) | APPROVE (3 Low: L-A add `receivablesDeepLink` flag to `destinationOf`; L-B G-API wording circular; L-C WP-C34-2 is a creation, and `numberPolicy.test.ts` forbids toFixed/toLocaleString/Intl.NumberFormat in `launcherModel.ts`) | WP-C34-1, WP-C34-2, WP-C34-5 | WP-C34-2b (edits reserved messages.ts), 3, 4, 6, 7, 8 |
| C16 recurring schedules | rev 1 `claude/design-clearance-c16` @ 1cd79d34471d; rev 2 in progress | `claude/c16-review` @ c3018efad01a (Opus) | REQUEST-CHANGES (6 Medium, 6 Low) | none until delta review | all |
| C31 Learning Mode coverage | rev 2 `claude/design-clearance-c31b` @ e74b87a9e6d3 | `claude/c31-review` @ 57c9779bd015; delta review in progress | REQUEST-CHANGES on rev 1 (2 Medium); rev 2 under delta review | WP-C31-1 (ratchet test) pending delta review | WP-C31-2..6 |
| C19 | author in progress | n/a | n/a | none | all |

New owner questions: Q-34-1 (show withheld reports; recommend no), Q-34-2 (accept no separate receivables export permission; recommend accept); OQ-C16-1..4 (template content source, manual run-now, pause/resume permission code, catch-up window location) plus the DraftOnly default vs D-634 D4/D-663 conflict (review M-6); OQ-C31-1..3. Design gate G1 stays OPEN for all items.

## 8. Update (later 2026-12-17): C16, C31, C35 rev 4 approved; C17, C19, C20 in revision

| Item | Latest revision | Latest review | Verdict | Releasable now (new files only) | Held |
|---|---|---|---|---|---|
| C35 rev 4 (adds inline G6 variant, R-C35-7) | `claude/design-clearance-c35d` @ de53be5c5fe4 | `claude/c35-rev4-review` @ c086e82a51d3 | APPROVE (3 Low: N4-L1 line 83 and criterion (1) say gateStateFor returns "exactly the state"; N4-L2 line 90 G6 under variant=page should say reads only; N4-L3 per-user wording left to C19) | WP-C35-1 (state function; `variant` output after this delta), WP-C35-2 | WP-C35-3/4/5; R-C35-6 Arabic review; pending C35 rev 5 for C20 requests (four extra licence codes, installation-wide "licence" wording, G16 write-control rule) |
| C16 recurring schedules | `claude/design-clearance-c16c` @ 31586beb9b9c (rev 3) | `claude/c16-confirm-review` @ f6d0e5dd6d7d (earlier: c16-review c3018efad01a, c16-delta-review 40a2b36c57ac) | APPROVE (2 Low: R-C35-7 now exists in C35 rev 4; add the write-403-inline and `ctx.idempotent:false` assertions to WP-C16-1 criterion 5) | WP-C16-1 (`apps/web/src/recurring/` model + test), WP-C16-2 (file creation only) | WP-C16-3..6 (GatePanel, catalogue registration, backend routes R-C16-1..9, fidelity audit) |
| C31 Learning Mode coverage | `claude/design-clearance-c31b` @ e74b87a9e6d3 (rev 2) | `claude/c31-delta-review` @ 3aef10e25916 | APPROVE (3 Low D-1..D-3: name learningLazy*/FieldHelpLazy/GuidedLazy tests, WP-C31-1 imports PAGES from ./registry only, editorial-review sentence placement and T3 reviewer model) | WP-C31-1 (ratchet test) | WP-C31-2..6 |
| C34 | unchanged (approved, section 7) | | | | |
| C19 security notices tab | rev 1 `claude/design-clearance-c19` @ 951ace9d01b0; rev 2 in progress | `claude/c19-review` @ c979e410b883 (Opus) | REQUEST-CHANGES (1 High: duplicates approved C9b; 1 Medium; 7 Low). Decision: C9b stays the authority; C19 rescoped to the detailed WP-C9b-7 tab design | none from C19 beyond C9b's own packages | all |
| C17 migration wizard | rev 1 `claude/design-clearance-c17` @ 1ce9ba001257; rev 2 in progress | `claude/c17-review` @ d7988e1c0245 (Opus) | REQUEST-CHANGES (1 High: competes with approved C9c template step; 3 Medium; 6 Low). Decision: C9c stays the authority for the template step; C17 adds only the analysis wizard | none | all |
| C20 licence status/banners/read-only | rev 1 `claude/design-clearance-c20` @ 06ab7ae2583f; rev 2 in progress | `claude/c20-review` @ 629a185cdfba (Opus) | REQUEST-CHANGES (5 Medium, 10 Low) | none | all |

Owner questions added: Q-20-1..3 (Q-20-2: D-577 mode 2 vs desktop offline-draft behaviour, conflict not decided by Cloud), OQ-C16-5 (DraftOnly default vs D-634 D4/D-663), OQ-C19-1 (read-only privileged-approval list; recommend no; cite PHASE-NOTIFICATION-CENTER.md line 24/61), OQ-C17-1/2. Design gate G1 remains OPEN for every item.

## 9. Update (later 2026-12-17): C17 and C19 approved; C20 approved; C24, C27 under review

| Item | Latest revision | Latest review | Verdict | Releasable now (new files only) | Held |
|---|---|---|---|---|---|
| C17 migration wizard (analysis) | `claude/design-clearance-c17c` @ f185557c144b (rev 3) | `claude/c17-confirm-review` @ 1fdfb9c1c9c6 (earlier: c17-review d7988e1c0245, c17-delta-review d8827ec7b7cb) | APPROVE (2 Low: C9c rev 2 has no stagePrefix/testId/file names, Local chooses them in WP-C9c-4; the host takes `steps` from `migrationWizardSteps` only in the analysis branch so WP-C9c-4 must not import from C17). C9c stays the template-step authority; retired: WP-C9c-6, former WP-C17-1, template half of WP-C17-2 | WP-C17-2 (analysis POST only), WP-C17-3, WP-C17-4, creation of WP-C17-5/6 (6 after Arabic editorial review) | WP-C17-7 (G-CAT, G-C9c, G-C35; C9c edit after WP-C9c-4), WP-C17-8 (owner-reserved OQ-C9c-1 residual, G-RES, G-0049), 9, 10 |
| C19 security notices tab | `claude/design-clearance-c19b` @ f2af19fe8866 (rev 2) | `claude/c19-delta-review` @ 9cbabcaf1ab8 | APPROVE (1 Medium text-only M-2: reconcile with approved C35 rev 4 4.2a, force `variant="inline"` first inside the tabpanel, accept shared wording; 4 Low) | nothing from C19 (C9b's WP-C9b-1/2 only) | WP-C19-3 (tab host = detail of WP-C9b-7, G-2), 6; 7, 8 blocked |
| C20 licence status/banners/read-only | `claude/design-clearance-c20b` @ 95831dbe70e0 (rev 2) | `claude/c20-delta-review` @ a02f21d6d67d | APPROVE (6 new Low: `gate.fallback` should be `error.generic`; two more internal codes; unreachable example code; refusal re-read exemption; editorial; fixture values vs Trial numbers) | WP-C20-1..3 | WP-C20-3b, 4..8 (BR-20-8 needs a C35 delta for four codes, G16 write-control rule, wording) |
| C24 first-run address + installer content | rev 1 `claude/design-clearance-c24` @ e8e94d32b11b | review in progress | pending | pending | pending |
| C27 desktop offline drafts | rev 1 `claude/design-clearance-c27` @ b61babd210fe | review in progress | pending | pending | pending |

Owner questions added: Q-24-1 (loopback http vs https-only; DS-15 says https only), Q-24-2 (no separate language step), Q-24-3 (installer deployment names), OQ-27-1 (offline new draft: no approved lookup source; recommend keep-on-device for drafts started online only), OQ-C17-1/2. Defect for Local: `syncEngine.ts:361-385` wipes unsent drafts on logout/switchScope against decided Q2/SRS 19 rule 6 (BR-27-2). Stale-text list for Local: C17 section 13. Design gate G1 remains OPEN for every item.

## 10. Update (later 2026-12-17): C24 approved; C27 rev 3 in confirmation; all twelve fidelity audits A1-A12 complete

Fidelity audits of Local implementations, all source-level (no builds or tests; native Windows/Tauri and real backend NOT VERIFIED), all against integration head 0657114b9458 (`origin/feature/batch-1-2-cloud`). Verdict REQUEST-CHANGES on all twelve; 0 Critical, 0 High; design gate G1 stays OPEN. Findings are for Local; none blocks anything.

| Audits | Record (branch @ head) | Medium / Low | Main findings |
|---|---|---|---|
| A1-A3 journal, chart of accounts, commercial documents; cash vouchers/transfers; stock | `claude/fidelity-audit-a1-a3` @ b4b37b11cdf4 | 8 / 10 | A1-M1 journal lines stack to cards at a container width of 850 px or less (app.css:510), which is the 1366x768 calculator-docked state; A1-M2 no current-head side-by-sides; A2-M1 cash voucher total rendered as muted help text (CashVouchers.tsx:477-481) vs bold reference line (F-4); A3-M2 stock screens lack captures/references; geometry gate covers only four screens (needs a protected-file decision by Cloud/owner) |
| A4-A6 Lw16 report kit; Lw26 views; cheques/receivables/alerts | `claude/fidelity-audit-a4-a6` @ 6d43bd619d29 | 13 / 14 | report screens do not use CollapsibleFilters/report-table kit; raw GUID filters and id columns (C3 not landed); aggregation "Total" vs partial scope (AggregationTrialBalancePage.tsx:45); bank workbench is three read-only pages not the DS-05 session workbench (no tracker row); cheque detail pane switches on viewport not container width (Cheques.tsx:20,201; app.css:1207), clipped in AR 1366/960; REGISTERED_SCREENS empty so A4/A5 pages unreachable |
| A7-A9 exchange rates; imports/notification center/document activity; shell | `claude/fidelity-audit-a7-a9` @ e1289bcad88a | 10 / 8 | A7-M1 default "Effective from" is the UTC date (ExchangeRates.tsx:16) and the effective date selects the rate: Opus accounting review of this finding in progress (`claude/a7m1-review`); A7-M3 toLocaleString (ExchangeRates.tsx:140); A8-M1 raw `event.kind` in Imports history (Imports.tsx:917); A9-M1 automatic floating-calculator guard (D-498) hard-wired to Journal selectors (calcWindow.tsx:138-144), A9-M2 floating calculator covers the Account cells in the journal capture |
| A10-A12 settings-class pages; Learning/Information Panel/tours; desktop address gate | `claude/fidelity-audit-a10-a12` @ acb7caa3d398 | 8 / 10 | A10-M1 `numbering.doc.*` has no keys for stock_receipt/stock_issue/stock_transfer/purchase_order (raw key shown; Numbering.tsx:45, ApprovalPolicies.tsx:156); A10-M2 native selects on six pages; A10-M3/M4 Save below the fold at 960x600; A11-M2 thin coverage (17 pages, 2 tours, 1 field help, 3 providers; see C31); A12-M1 no "Test connection" (see C24), A12-M2 no first-run language step (Q-24-2); possible Opus accounting review needed if Information Panel journal totals (providers.ts:8) add decimals on the client |

C24 first-run address + installer content: rev 2 `claude/design-clearance-c24b` @ 618e8cdb9620, `claude/c24-delta-review` @ c1d126e7222d, APPROVE (2 Low: native probe needs result codes for a refused (busy/too frequent) or oversized call and a number for the minimum interval before WP-C24-5; the capability "denied without grant" statement must stay NOT VERIFIED and its test needs a second window or the Tauri mock runtime). Releasable now (new files only): WP-C24-1 (`messages.backendtest.ts` + `apps/web/src/backendtestMessages.test.ts`), WP-C24-2 (`first-run-address.spec.ts`). Held: WP-C24-3..8. Q-24-1..3 remain owner questions.

C27 desktop offline drafts: rev 3 `claude/design-clearance-c27c` @ 7582a13beb49; `claude/c27-delta-review` @ 4d86aadabf7e (REQUEST-CHANGES: 1 Medium DM-1, all eleven earlier findings closed); confirmation review in progress. Nothing releasable until it is confirmed.

## 11. Final update (2026-12-17): C27 approved; A7-M1 reviewed; consolidated owner questions

### 11.1 C27 and A7-M1

- **C27 desktop offline drafts** rev 3 `claude/design-clearance-c27c` @ 7582a13beb49; confirmation review `claude/c27-confirm-review` @ 60f332395cde: APPROVE (0 Critical/High/Medium; 1 Low CL-1: tracker rows C27-W1..W4 should say "after confirmation review"). Releasable now (new files only): WP-C27-1, WP-C27-2 (catalogue file, unregistered), WP-C27-3, WP-C27-4. Held: WP-C27-2b, 5, 6, 7 (BR-27-2), 8 (R-27-3/C7/BR-27-8), 9. Defect for Local: `syncEngine.ts:361-385` wipes unsent drafts on logout/switchScope against decided Q2/SRS 19 rule 6.
- **A7-M1 effective-date default** (Opus accounting review, `claude/a7m1-review` @ 751eddfd058e, record `docs/review-records/a7-m1-effective-date-default-review-2026-12-17.md`, audited head 0657114b9458): confirmed real, **Medium**. `ExchangeRates.tsx:16` seeds "Effective from" with the UTC date; the company business date is defined in the company time zone (`FiscalCalendarService.TodayAsync`, D-278), so no new accounting rule is needed. Between 00:00 and 03:00 local in UTC+3 the default is the previous day. Not High: posted journals keep their own rate copy, and the field is visible, required and editable.
  - Covered for Exchange Rates by C8 F-4, acceptance A3, WP-C8-1 and the WP-C8-4 company-zone helper (fixed-clock test across midnight; `formatDateOnly` is display-only). No C8 addendum needed.
  - R-1 (Medium, outside C8, one tracker row for Local after WP-C8-4, Journal first): the same UTC default on `Journal.tsx:135` and `:101` (decides fiscal period and rate); UTC report "to" defaults in `CashMovementReport.tsx:17`, `FinancialStatements.tsx:22`, `LedgerReports.tsx:20`; `journalGuide.test.tsx:228` asserts the UTC value; browser-zone defaults correct only when it equals the company zone in `cashDocs.tsx:18`, `CommercialDocuments.tsx:32`, `StockDocuments.tsx:32`, `StockAdjustmentPanel.tsx:15`, `StockBalances.tsx:16/18`, `Stocktakes.tsx:31`, `NegativeStock.tsx:15`, `Pricing.tsx:27`, `Taxes.tsx:20`. `FiscalYears.tsx:294` is already correct. No owner decision needed.
  - R-2 (Low): C8's UTC fallback while the zone is unset is acceptable. NOT VERIFIED: runtime behaviour, whether a journal draft gets its rate at save or at posting, native Windows/Tauri, real backend. Design side functional-only.

### 11.2 Status of every clearance (all approved; design gate G1 OPEN for all)

C3/C4, C5, C6, C7, C8, C9a, C9b/C9c, C11, C16, C17, C19, C20, C24, C27, C31, C34, C35 (rev 4) are APPROVED at the revisions and reviews listed in sections 1-10 and above. Blocked, with blockers in `DESIGN-QUEUE-FULL-ROADMAP.md`: C12, C21 (D-569), C22, C23, C25, C26, C28, C29, C30, C32. Audits A1-A12 complete (REQUEST-CHANGES, 0 Critical/High). No independently executable design work remains.

### 11.3 Consolidated owner questions (open)

C4 OQ-1; C5 OQ-C5-1..4; C6 OQ-C6-1/2/4; C7 OQ-C7-1/2/3/4/6; C8 Q-C8-1..7 (Q-C8-6: D-637 vs D-646 FX-2/D-649); C9a OQ-1; C9b OQ-C9b-1; C9c OQ-C9c-1 (residual, owner-reserved); C10 OQ-C10-1; C11 OQ-C11-1/3; C16 OQ-C16-1..5; C17 OQ-C17-1/2; C19 OQ-C19-1/2; C20 Q-20-1..3 (Q-20-2: D-577 mode 2 vs desktop offline drafts); C24 Q-24-1 (loopback http vs https-only), Q-24-2, Q-24-3; C27 OQ-27-1; C31 OQ-C31-1..3; C34 Q-34-1/2; C35 OQ-C35-1/2. Carried over: HYG6/HYG9 deletion groups, Q-C4 protected package, vite lockfile PR, Q-L2 tick-driver activation, PostgreSQL template-database revival.

### 11.4 Open Lows for Local / later revisions (non-blocking)

C35 N4-L1..L3 (rev 5 also for C20's four extra licence codes, installation-wide wording, G16 write-control rule); C16 criterion 5 assertions; C31 D-1..D-3; C19 M-2 text reconciliation with C35 rev 4; C20 six Lows; C24 native-probe result codes and interval; C27 CL-1; stale "open" decision texts in C17 section 13.

## 12. Continuation session (2026-12-17, later): Q-L34 audit, C2 addendum, reconciliation, blocked queue

Branch for this and later Cloud records: `claude/adoring-keller-0esvwk` (the continuation session's assigned branch; the earlier `claude/cloud-audit-2026-12-17` @ ea23e42b6e78 had not advanced). Local copies files only. Integration head read at start: `origin/feature/batch-1-2-cloud` @ 6b5f57e3b69d; Local deliveries read: `local/q-l34-c1-shell` @ 047e9e1877cb (not integrated), `local/q-l35-package-reconciliation`, `local/q-l36-ready-packages` @ 9101c4d8b, `local/q-l37-c2-wp6`, `local/q-l38-web-baseline`.

### 12.1 Q-L34 independent design-fidelity audit
`docs/review-records/design-fidelity-audit-q-l34-2026-12-17.md`: REQUEST-CHANGES for merge to `main`; 0 Critical, 0 High, 5 Medium, 4 Low; G1 OPEN. Medium: QL34-M1 seven of 18 first-state captures are error/denial states; M2 tab strip above the page title (no page title on three tabbed screens); M3 native date and file controls leak browser locale into Arabic; M4 sidebar length, active item not scrolled into view, uneven item rhythm (design decision: keep the approved flat order, accept length on three conditions); M5 raw GUID inputs (blocked on C3). Missing evidence list is in the record. Integration of Q-L34 stays Local's call.

### 12.2 C2 addendum 1 (answers Q-L35-3, Q-L37-2, Q-L37-3)
`docs/evidence/design/CLEARANCE-C2-ADDENDUM-1-409-handling-and-remaining-texts.md` (needs an independent delta review of its Arabic wording before WP-C2-7 mounts). Contract facts verified in source: `existingSessionId` (R-1) and `importId`/`importedAtUtc` (R-4) exist; statement `amount` is already the unmatched remainder, so review finding M-5 and the key `col.statementAmountFull` are superseded; new keys `lwb1.recon.session.alreadyOpenLink|alreadyOpenNoLink|openExisting`, `lwb1.recon.import.originalRef`, `lwb1.recon.col.statementRemaining`, `lwb1.recon.session.close`; retired: `col.statementAmountFull`, `statementLines.partialNotice`, `session.alreadyOpen`.
Other open Local design requests (not C2): Q-L36-1..8 are transport/index/registration requests for Local's own files (no design content); Q-L35-5 six `lwb1.entity.*` texts: answered in `docs/evidence/design/CLEARANCE-C3-ADDENDUM-1-entity-texts.md` (five accepted as written from `b71e91af5`, `scope_changed` reworded to "company"; independent review requested); Q-L35-4 (C2 row 1019) waits for the workbench screen.

### 12.3 A1-A12 reconciliation against the current tree
`git diff --stat 0657114b9458 origin/feature/batch-1-2-cloud -- src/frontend` is EMPTY: no frontend file changed between the audited head and the current integration head. Every finding therefore keeps its published state (OPEN; those covered by an approved clearance are OPEN pending implementation, not fixed). Exceptions: A4/A5 "REGISTERED_SCREENS empty, pages unreachable" is FIXED BUT NOT VERIFIED on `local/q-l34-c1-shell` (unintegrated; see 12.1 for what the registration made visible). Classified so far: A7-M1 OPEN (Local row R-1, Opus-confirmed, section 11.1); A11-M2 OPEN (C31 approved, WP not implemented); A12-M1 OPEN (C24); A10-M1/M2 OPEN; A1-A3 and A8-A9 findings OPEN. No finding is FIXED AND VERIFIED. SUPERSEDED/BLOCKED per finding was NOT re-derived item by item this session; the audit records (section 10) hold the 81 items and remain the single list.
Information Panel journal totals (the A10-A12 accounting question): `infoPanel/providers.ts` publishes `draftTotals` "exactly as the screen's footer shows them"; the screen sums with `addDecimal` on decimal text (`Journal.tsx:84-85`, `ledgerCommon`), not floats, and the panel adds nothing itself. No Opus review commissioned. Low note for Local: `Journal.tsx:40` and `:315` use `Number(...) > 0` for sign/visibility tests (non-monetary, but should use the decimal helper per numberPolicy).

### 12.4 Blocked design queue, re-evaluated against the current integration head
Checked: `src/backend/Hasm.Api` still has no HTTP surface for backup/restore (C22), signed update (C23), audit viewer (C25; only `Auth/AuditSetup.cs`), licence activation/entitlement (C21, C32), language packs (C30) or revaluation/back-dated recalculation (C12); only `Company/InterBranchEndpoints.cs` (read report) for C28 and `TaxEndpoints.cs` for C26. Owner gates unchanged (D-569 for C21, Q-TAX for C26, P11 and D-214 for C28, 3.8D-Q1..Q5 for C12, signed language-pack trust model for C30). Result: C12, C21, C22, C23, C25, C26, C28, C29 (partly), C30, C32 remain BLOCKED with the blockers recorded in `DESIGN-QUEUE-FULL-ROADMAP.md`; nothing became executable. Next events that would unblock: an HTTP contract for each of C22/C23/C25/C21/C32 (Local or backend owner), owner answers to D-569, Q-TAX, P11, 3.8D-Q1..Q5, and the language-pack trust model.

### 12.5 Open design-owned Lows (section 11.4) and why they are unchanged
Not authored this session because each needs an author revision plus an independent reviewer and the session ran with one agent: C35 rev 5 (C20's four extra licence codes, installation-wide wording, G16 write-control rule), C19/C35 text reconciliation, C16 criterion 5 assertions, C20 six Lows, C24 native-probe result codes and minimum interval (also: no native probe command exists in `src/desktop/src-tauri/src` at the integration head, so the codes cannot be fixed against code yet), C27 CL-1, C17 section 13 stale open-decision texts, (C3 addendum is done, 12.2). They remain the next executable design tasks.

### 12.6 Owner decision package
`docs/evidence/design/OWNER-DECISION-PACKAGE-2026-12-17.md` (draft by a subagent, lead spot-checked only; 49 IDs: 29 genuine owner decisions in 5 themes with an answer sheet, 16 routine design decisions Cloud makes, 1 for Local, 2 already decided (OQ-C11-3 by D-256; OQ-C16-5 by D-634 D4/D-663, which conflicts with C16's DraftOnly text), 1 merged duplicate). Unverified items are listed in the package header.

# Batch 0: owner decisions outstanding (agenda for the Product Owner)

Status: PREPARATION, documentation only (main `bdaf9a99`, 2026-12-14). Lists every entry of [QUESTION-REGISTER.md](QUESTION-REGISTER.md) whose field 11 is "PO approval: Y" (112 entries) and that is not APPROVED, grouped into sittings in the style of the 2026-12-14 owner package (DP ids reused). Nothing here is decided; the question text, options and recommendation live only in the register entry (one source of truth). How to record an answer: [README.md](README.md) section 3. Default when nothing is answered: the status quo stays (disabled or fail-closed), as in the 2026-12-14 package.

Notation per item: `id` (DP id) [blocks: implementation | activation | validation | release | none] short subject. "implementation" means coding of that slice cannot finish correctly without the answer; "activation" means code can be finished fail-closed but cannot be switched on; "validation"/"release" means only acceptance waits.

## 1. Sittings

### Sitting A: permissions, presets and visibility (answers only; no SQL bytes; about 30 minutes)
Unblocks operational use of everything already wired (audit: Alpha usability).
- Q-ADM-001 [activation] operational preset roles (Accountant, Cashier, Sales, Purchasing, Storekeeper, Auditor, Report designer): approve the principle and receive the matrix.
- Q-ADM-002 [implementation] cost/price visibility permission (SRS 4.2).
- Q-ADM-003 [activation] default approval policies seeded for new companies.
- Q-ACC-008 [activation] back-dating approval condition (SRS 4.2 "dates").
- Q-RPT-003 (DP-01) [activation] LW-M14 export/view codes.
- Q-AR-002 (DP-01) [activation] allocation codes.
- Q-RPT-004 (DP-02) [activation] LW-M12 presets (print, reconciliation, recurring).
- Q-CASH-014 (DP-02) [activation] reconciliation presets and 0074 activation condition.
- Q-ADM-007 (DP-02) [activation] support bundle may read system schema levels.
- Q-RPT-005 (DP-03) [activation] report designer codes.
- Q-CASH-007 [activation] cheque codes and policy maker-checker.
- Q-MIG-002 (DP-05) [activation] preset of `company.migration.analyze`.
- Q-ADM-009 [implementation] Trial module allow-list ("basic modules only").

### Sitting B: accounting and business policy (answers; no professional sign-off is claimed by any answer; about 45 minutes)
B1 posting, periods, branches
- Q-ACC-001 (DP-11) [activation] order and form of the D-214 staged activation instruction.
- Q-ACC-006 [activation] close blockers, zero materiality threshold.
- Q-ACC-010 [implementation] which transactions create inter-branch clearing lines.
- Q-ACC-011 [implementation] self-balancing branches or analytical only.
- Q-ACC-019 [activation] PA-2 validation scenarios before the condition is lifted.
- Q-ACC-015 [release] V-12 rounding-residual mechanism (mirror of Q-FX-1).
- Q-ACC-004 [validation] prior-period errors: correction only (restatement as gap).
B2 sales and receivables
- Q-SAL-002 [implementation] cash/mixed sale: auto-drafted receipt voucher.
- Q-SAL-003 [activation] credit-limit mode and exposure base.
- Q-SAL-004 [implementation] sales of tracked items (reverses an accepted default; SRS 9.1).
- Q-AR-003 [implementation] advances as contract liability.
- Q-AR-008 [validation] bad-debt write-off document.
- Q-ACC-014 [implementation] ESC-2 expected-return estimate input.
B3 purchasing (DP-06)
- Q-PUR-001 [implementation] partial invoice difference (OPEN; refusal stays; specialist).
- Q-PUR-002, Q-PUR-003, Q-PUR-004 [implementation] link row, return poster, GRNI net equality (the lead may reclassify these three as TECH).
B4 inventory
- Q-INV-001 (DP-08) [implementation] expiry-disposal mapping shape.
- Q-INV-006 [implementation] reservation override (Q-R7).
- Q-INV-011 [implementation] inter-branch transfers one-step or in transit.
- Q-INV-002 [none] split the 3.8C roadmap row.
- Q-INV-012 [none] consignment out of scope.
B5 cash, cheques, bank
- Q-CASH-005, Q-CASH-006 [implementation] cheque re-presentation; outgoing returned/stopped.
- Q-CASH-010 [implementation] reconciliation closing rule with outstanding items.
- Q-CASH-013 [implementation] bank charges as drafted vouchers.
B6 foreign currency
- Q-FX-004 [implementation] remeasurement as delta to carrying value.
- Q-FX-005 [implementation] monetary flag on accounts.
B7 data migration
- Q-MIG-001 (DP-04) [activation] receivable opening control account (C).
- Q-MIG-006, Q-MIG-007 [implementation] FIFO opening layers; opening cheques.
- Q-MIG-005, Q-MIG-008 [none] legacy profiles; open orders re-entered.
B8 other policy
- Q-CDF-010 (DP-02 N-321/AR-34) [implementation] recurring auto-submission into approval.
- Q-LIC-005 (DP-10) [implementation] over-limit selection before first choice; re-selection cooldown; W-2..W-4.
- Q-LIC-007 [implementation] Trial counting along a commercial chain; opening-data criteria.
- Q-BKP-003 (DP-16 R3) [activation] lost-tail events at cutover.

### Sitting C: exact SQL or guard authorizations (only when the lead presents generated bytes, the number from Q-ADM-010 and the review record; about 15 minutes per batch)
Template for each: "I authorize exact bytes sha256 `<hash>` of `<path>` (`<commit>`)." Any byte change or renumbering voids it.
- Q-MIG-003 (DP-14) [activation] system 0049 M2b permission seed.
- Q-PUR-007 (DP-15) [implementation] S6 revision 6: DESIGN approval now possible; exact SQL later.
- Q-LIC-003 (DP-13) [activation] licensing L4a/L4b/Trial counter/service schema; 64-bit serial.
- Q-IDN-001 (DP-12) [implementation] 4.1 S5 revoke reason (decision A/B/C/D first, bytes later).
- Q-IDN-002 [activation] notice mark-read GRANT (mechanism not drafted yet; OPEN).
- Q-BKP-001, Q-BKP-002 (DP-16) [implementation] cutover persistence; approval operations.
- Q-CDF-014, Q-RPT-006 (DP-17) [implementation] recurring template; report designer persistence.
- Q-ACC-018 [activation] guard gap 0055/0058 (ODP-15).
- Q-CDF-006 [activation] slice 5k guard replacement (ODP-10).
- Q-TAX-005, Q-TAX-006 [implementation/activation] tax categories CHECK; S4d-7 tax migration.
- Q-INV-004 [implementation] third tracking parent (ODP-07).
- Q-INV-007 (DP-09 Q4) [implementation] method-conversion guard diff.
- Q-CASH-002 [activation] PA-3 guard, PA-4 replacement.
- Q-FX-011 [activation] year-end foreign-balance guard replacement.
- Q-MIG-009 [implementation] M4b-M11 financial-writing slices.

### Sitting D: protected files and CI (the owner applies the `ci-change-approved` label; about 20 minutes)
- Q-SEC-002 (DP-20) [activation] C-1, C-3 (SA-04/SA-05), C-5, C-6, stage-3 node tests (the DF-03 pin was authorized and merged in #808).
- Q-LIC-004 (DP-19) [activation] licensing CI patch 1 now, patch 2 after a green main run.
- Q-WIN-001 (DP-18) [implementation] installer exemption patch `fb900110...e86e`.
- Q-WIN-002 (DP-23) [implementation] accept the S1b solutions for installer Q4/Q6/Q9/Q11 (direction D-544 already given).
- Q-WIN-005 [validation] includes the instruction for a hosted Windows CI job (workflow change).

### Sitting E: product scope and platform (answers; about 30 minutes)
- Q-LNX-001 (DP-24) [implementation] Linux backend scope; Q-LNX-002 distributions/packaging; Q-LNX-003 CLI setup equivalence.
- Q-WIN-003 [implementation] mandatory wizard steps; Q-WIN-005 [validation] Windows support matrix and VMs.
- Q-RPT-007 [implementation] minimum scope of the visual report designer.
- Q-PRT-001, Q-PRT-002 [implementation] standard print templates list; pro-forma printing.
- Q-UI-003 [none] German UI not shipped in Release 1.
- Q-RPT-002 [none] no net-profit allocation report.
- Q-TAX-004 [none] withholding tax out of Release 1.
- Q-ADM-008 [release] named security operator as a wizard step.
- Q-QA-005 [release] user/administrator documentation format; Q-QA-007 [validation] previews reinstalled.

### Sitting F: commercial, external and calendar items (start in parallel; long lead times)
- Q-ACC-017 (DP-22) [release] engage the Syrian accounting specialist; Q-ACC-016 [release] supply R-01..R-03 sources.
- Q-UI-001 [release] human Arabic terminology/content reviewer (combine with Q-ACC-017).
- Q-LIC-002 (DP-21) [activation] licensing hosting and key custody; Q-LIC-006 [release] prices.
- Q-UPD-001 [release] update-signing key custodian; Q-UPD-002 (DP-21) [release] code-signing certificate; Q-UPD-003 [release] distribution channel.
- Q-QA-001 (DP-24) [validation] reference environment; Q-QA-003 [release] milestone definitions and signatory; Q-QA-006 [release] Beta pilot customer; Q-QA-008 [release] screen-reader tester.
- Q-SEC-001 (DP-25) [release] V-10/V-11 independent approver mechanism.
- Q-UI-004 [implementation] Codex access confirmation (UI capacity).
- Q-UI-005 [validation] CV-REF cash-voucher reference: supply artwork or accept production-only evidence (added by the reconciliation).
- Q-ADM-011 [validation] owner Windows/WSL run of the Local-environment tooling branches, or drop them (added by the reconciliation).

### Sitting G: activation instructions (only when each gate's evidence is bound to the exact head)
- Q-CDF-007 [activation] register role-0 sales types; effect types per Q-ACC-001.
- Q-SEC-009 [activation] 0072 quotas and scanning.
- Q-BKP-004 (DP-25) [activation] 4.3-ACT, CUTOVER-ACT, REL-ACC (recommended: defer to Beta preparation).
- Q-CASH-012 [activation] V-37 correction design before 0074 activation (owner sees the design, then the migration).

### Waiting for research, not for an owner answer (the owner arranges sources; see RESEARCH-PLAN.md)
- Q-TAX-001, Q-TAX-002 [activation] Syrian indirect tax and tax rounding (R-04).
- Q-PUR-008 (DP-06 item 6) [activation] expected tax source on supplier invoices.
- Q-CASH-008 [implementation] cheque endorsement law.
- Q-FX-003 [release] IAS 29 / Syrian pound; Q-FX-006 [validation] exchangeability and multiple rates.

## 2. Blocker view (what waits on what)

| Blocks (field 12) | Owner-needed entries | Where they are | Independent work that continues meanwhile |
|---|---|---|---|
| implementation | 47 | mostly Sittings B, C, E (each item above carries its tag) | every slice can be coded fail-closed up to the point the answer decides; the 53 TECH entries need no owner |
| activation | 35 | Sittings A, C, D, G and Q-ACC-001 | full implementation and testing behind closed gates |
| validation | 8 | Q-ACC-004, Q-AR-008, Q-FX-006, Q-WIN-005, Q-QA-001, Q-QA-007, Q-UI-005, Q-ADM-011 | implementation and activation |
| release | 15 | mostly Sitting F, plus Q-ACC-015, Q-ADM-008, Q-FX-003, Q-QA-005 | everything before RC |
| none (scope confirmations) | 7 | Q-INV-002, Q-INV-012, Q-MIG-005, Q-MIG-008, Q-RPT-002, Q-TAX-004, Q-UI-003 | everything; they only prevent scope creep |

The exact per-entry value is in the "Blocks" column of [ANSWER-REGISTER.md](ANSWER-REGISTER.md) (filter "Owner decision needed = Y"). Counts are per entry as recorded in field 12 (an entry is counted once). Deferral: every "validation", "release" and "none" item (and Sitting G) can be answered later without delaying Internal Alpha; Sittings A and B and Q-ADM-010 (lead) give the largest unblock and should come first; Sitting F should start now as calendar items because the specialist, signing certificate, hosting and reference environment have lead times of weeks.

## 3. Confirmations of findings (no new decision; a one-line acknowledgement keeps the trackers consistent)
The register shows that these items are already decided although some tracker still calls them open: Q-ACC-009 (P11 2026-12-11 governs; confirm), Q-INV-008 (RQ-1..16 by D-255), Q-FX-001/Q-FX-002 (Q-FX-1..3 by 2026-12-11), Q-WIN-002 (D-544 direction), Q-CDF-017 (D-608), Q-IDN-003 (D-080 (7)), Q-PUR-005 (D-258 LQ-8), Q-MIG-004 (topics 1-12). Recommended owner line: "Confirm findings 1-12 of the Batch 0 register; the cited records govern."

## 4. DP cross-reference (every DP-01..DP-25 is absorbed)
DP-01: Q-RPT-003, Q-AR-002. DP-02: Q-RPT-004, Q-CASH-014, Q-ADM-007, Q-CDF-010, Q-CDF-011, Q-PRT-002, Q-PRT-004, Q-PRT-005, Q-RPT-010, Q-CASH-010, Q-CASH-011, Q-CASH-012, Q-QA-002 (N-items and OD-PERF). DP-03: Q-RPT-005. DP-04: Q-MIG-001. DP-05: Q-MIG-002. DP-06: Q-PUR-001..Q-PUR-006, Q-PUR-008. DP-07: Q-ACC-009. DP-08: Q-INV-001. DP-09: Q-INV-007, Q-INV-008. DP-10: Q-LIC-005. DP-11: Q-ACC-001. DP-12: Q-IDN-001 (and Q-IDN-002 for the D-597 note). DP-13: Q-LIC-003. DP-14: Q-MIG-003. DP-15: Q-PUR-007. DP-16: Q-BKP-001, Q-BKP-002, Q-BKP-003. DP-17: Q-CDF-014, Q-RPT-006. DP-18: Q-WIN-001. DP-19: Q-LIC-004. DP-20: Q-SEC-002. DP-21: Q-LIC-002, Q-UPD-002. DP-22: Q-ACC-017. DP-23: Q-WIN-002. DP-24: Q-LNX-001, Q-QA-001. DP-25: Q-SEC-001, Q-BKP-004, Q-SEC-003, Q-ACC-015.

Migration-number allocation (DP package section 5) is a lead act, recorded as Q-ADM-010 (PO approval N); it must precede every Sitting C hash.

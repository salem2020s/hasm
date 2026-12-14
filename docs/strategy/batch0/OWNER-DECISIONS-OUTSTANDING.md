# Batch 0: consolidated residual owner actions (after the 2026-12-14 owner acceptance)

Status: PREPARATION, documentation only (2026-12-14); D1-D9 decided by the Product Owner the same day (section 2). Supersedes the earlier "112 entries in sittings A-G" agenda: most of those entries are now accepted directions (section 1). This file lists only what the owner must still do, with the milestone at which it becomes necessary. Nothing here is a decision, authorization, activation or professional sign-off. Sources: [QUESTION-REGISTER.md](QUESTION-REGISTER.md) (per-entry "Reconciled" lines, single source of truth) and [reconciliation/R1, R2, R3](reconciliation/) Parts 2-4 as corrected by [REVIEW-R1-R3.md](reconciliation/REVIEW-R1-R3.md) and [REVIEW-R2.md](reconciliation/REVIEW-R2.md). Default when nothing is answered: the status quo stays (disabled or fail-closed). Answer convention: [README.md](README.md) section 3.

## 1. Accepted by the 2026-12-14 owner acceptance (do not re-ask)

Scope as recorded at the top of the register: the product/business and technical directions of the review are accepted as the basis for Batch 0 consolidation; the 54 previously approved answers are preserved; RECOMMENDED entries are recorded as accepted direction after consistency checks; CONDITIONAL entries are accepted as direction only and every stated condition stays binding; the 25 OPEN entries are not closed; nothing is authorized (exact migration/guard/protected-file bytes, D-214 or any activation, procurement or expenditure, legal or professional sign-off, production data, release, tooling/CI/agent-limit changes).

Resulting dispositions (223 entries): ACCEPTED-APPROVED 54, ACCEPTED-RECOMMENDED 79, ACCEPTED-CONDITIONAL 65, OPEN 25 (index: [ANSWER-REGISTER.md](ANSWER-REGISTER.md)). Of the 112 entries that formerly needed the owner: 61 ACCEPTED-CONDITIONAL, 32 ACCEPTED-RECOMMENDED, 19 OPEN. None is re-asked; what remains is below.

Confirmations of findings 1-12 of the register (Q-ACC-009, Q-INV-008, Q-FX-001/002, Q-WIN-002, Q-CDF-017, Q-IDN-003, Q-PUR-005, Q-MIG-004 are already decided by the cited records) need only a one-line acknowledgement, no decision.

## 2. Decided by the Product Owner (2026-12-14, final Batch 0 acceptance)

The Product Owner approved the final plans and decided D1-D9 in the project session (typed 2026-12-14; recorded once in `docs/DECISIONS.md` D-634 and the register row `OWNER-2026-12-14-FINAL-PLANS-D1-D9`). The decision text below is the owner's; the former recommendations and Needed-at columns are superseded. Per-question lines are in [QUESTION-REGISTER.md](QUESTION-REGISTER.md) ("Owner decision (2026-12-14)").

| # | Decision (owner text) | Questions |
|---|---|---|
| D1 | Retain current-period controlled correction and disclosure for Beta; include presentation-only restated comparatives as a Release 1 target where the qualified specialist confirms applicability; never reopen or modify Final Closed ledger periods; no IAS 8 compliance claim without supporting functionality and evidence. | Q-ACC-004 |
| D2 | Continue Release 1 with documented IAS 29 limitations; obtain specialist confirmation of applicability and authoritative index sources; no unsupported IFRS compliance claims; unrelated development continues. | Q-FX-003 |
| D3 | Approved: tracked-item sales, deliveries and returns are in Release 1; the previous refusal is an interim restriction not a permanent exclusion; preserve explicit lot/serial allocation, expiry protection, traceability, quantity and costing requirements; activation remains subject to existing gates. | Q-SAL-004 (T-SAL-004 owner-approved scope; activation still gated) |
| D4 | Approve option (i) with submit-into-approval as default; automatic posting only for eligible document types where approved policy, permissions, segregation of duties and open-period requirements permit; D-212 and mandatory independent approval rules remain binding. | Q-CDF-010 |
| D5 | Retain D-627: customer-managed external scanning; no mandatory Windows Defender adapter, no bundled antivirus; existing scanner policy and activation requirements preserved. | Q-SEC-008 |
| D6 | Support trusted certificates and enterprise CA certificates; for standalone customer deployments support a securely managed local CA approach where appropriate with documented trust installation, renewal, revocation and key protection; reconcile explicitly with D-279; never disable TLS certificate validation. | Q-SEC-005 (reconciled with D-279 in D-634) |
| D7 | Keep the existing permission-aware print-label default unless an independent security review identifies a genuine need for change. | Q-PRT-005 |
| D8 | Defer commercial pricing, procurement, certificate purchases, hosting expenditure and customer Beta commitments to their milestones; continue independent implementation; Codex availability is not a blocker; keep existing Local tooling branches unmerged unless a genuine product dependency requires them. | Q-UPD-001/002/003, Q-LIC-002/006, Q-QA-006, Q-QA-001, Q-UI-001, Q-UI-005, Q-QA-008, Q-UI-004, Q-SEC-001, Q-ADM-011, Q-QA-003, Q-ADM-003 |
| D9 | Prepare the consolidated professional accounting and legal research package; actual specialist engagement, legal applicability confirmation and professional sign-off remain outstanding and must not be marked complete; unaffected implementation continues. | Q-ACC-016/017, Q-AR-007, Q-TAX-001/002/004, Q-PRT-007, Q-FX-002/006 |

Also accepted: the former Sitting A directions are already accepted; general approval is NOT requested again. The only remaining need there is the preset matrix as exact artifacts and the separate exact-hash authorizations of section 3.

## 2a. Still outstanding after these decisions (with milestones; nothing is marked complete)

| Item | Needed at | Notes |
|---|---|---|
| Engagement of the qualified accounting specialist and legal/tax counsel; legal applicability confirmation; professional sign-off (D9; V-13/V-48; RP-02, RP-06, RP-07) | before any compliance claim (REL); tax texts before taxed-document activation (ACT) | The research package is prepared; engagement and sign-off are NOT done |
| Specialist confirmation that IAS 8 restated comparatives apply to the target customers (D1; T-RPT-007 target) and of IAS 29 applicability (D2) | before the restated-comparatives implementation / release statement | No IAS 8, IAS 29 or IFRS compliance claim until then |
| Authoritative IAS 29 index source and the legal exchange-rate source (D2; Q-FX-002/006) | before the IAS 29 and FX release statement | Evidence under `docs/sources/` |
| Preset matrix as exact artifacts and the separate exact-hash authorizations (section 3) | ACT, when the artifacts exist | Never requested before |
| Commercial items of D8 (pricing, procurement, certificates, hosting, Beta customers), at their milestones | RC / Beta; Q-LIC-006 before sales | No spending or commitment is authorized |
| Independent security review of the print-label default (D7), only if it finds a genuine need for change | before ACT | Default stays until then |
| Certificate slice record details (D6): owner-visible renewal, revocation and key-protection procedure | before the certificate slice completes | Reconciliation with D-279 recorded in D-634 |

## 3. Exact-artifact authorizations still required (none granted; each requested individually, only when the artifact exists)

Never requested now. Each is a future request, made after the lead's final migration-number allocation (Q-ADM-010, `docs/INTEGRATION-STATUS.md`), the generated bytes and an independent review bound to the exact head. Template: "I authorize exact bytes sha256 `<hash>` of `<path>` (`<commit>`)"; any byte change or renumbering voids it. The permission codes themselves are catalogue-only lead decisions (D-048); only preset grants and SQL need authorization.

| Artifact (entries) | Future, at milestone |
|---|---|
| D-214 staged activation instruction (Q-ACC-001), one format; per gate, with the per-gate review record | ACT, after the T-ACC-008 evidence pack |
| Guard gap 0055/0058 (Q-ACC-018); year-end foreign-balance guard (Q-FX-011); PA-3/PA-4 guards (Q-CASH-002) | ACT / M-PA |
| Tax CHECK and S4d-7 migration (Q-TAX-005, Q-TAX-006) | IMPL / ACT |
| Migration analyze preset, system 0049 M2b seed, M4b-M11 writing slices (Q-MIG-002, Q-MIG-003, Q-MIG-009) | ACT / IMPL |
| Preset matrix and preset migration, one authorization incl. the matrix (Q-ADM-001, Q-ADM-003; D-254, D-528 ODP-03=C, no auto-grants); preset grants of Q-ACC-008 C, Q-AR-002, Q-RPT-003/004/005 | Sitting-A-equivalent, when the preset migration exists (ACT) |
| Revoke reason (Q-IDN-001), notice mark-read GRANT (Q-IDN-002, mechanism not yet drafted) | Before the slice / before activation |
| Licensing L4a/L4b/Trial counter/schema (Q-LIC-003), licensing CI patches (Q-LIC-004) | Before licensing activation (blocker D-569 stays) |
| Cutover persistence and approval operations (Q-BKP-001/002); Q-BKP-003 lost-tail events | Before the slice / before activation |
| Installer exemption patch (Q-WIN-001), Q-WIN-002 solutions, C-1/C-3/C-5/C-6 node tests (Q-SEC-002): protected files, `ci-change-approved` label by the owner | Before slice / before activation |
| Activation instructions: 0072 quotas and scanning (Q-SEC-009); 4.3-ACT, CUTOVER-ACT, REL-ACC (Q-BKP-004) | Before attachment activation; Beta preparation |
| Q-INV-004 third tracking parent, Q-INV-007 method-conversion guard (or explicit scope deferral by RC), Q-CDF-006 5k guard, Q-CDF-014 recurring template, Q-PUR-007 S6 rev 6 | M-3.8C, M-3.8D Q4, M-3.13 5k, M-3.21, M-3.15 S6 |
| Cheque migrations (Q-CASH-004/005/006: exact rule-function, CHECK and consistency-trigger changes), cheque catalogue (Q-CASH-007), reconciliation activation (Q-CASH-014), role-0 sales types (Q-CDF-007) | M-3.19, M-3.19/3.20, M-3.16 |

## 4. Outstanding external evidence (not owner decisions)

Recorded in detail in the Part 4 tables of R1, R2, R3; no professional or legal validation is claimed.
- Specialist rulings (V-13/V-48; RP-01, RP-03, RP-04, RP-05): Q-PUR-001, Q-PUR-008, Q-PUR-010, Q-CASH-008 (cheque endorsement; Commercial Law arts 362-366 only a LEAD), Q-CDF-004, Q-INV-009/014, Q-ACC-004, Q-ACC-014/015.
- Syrian law texts never read: Companies Law 29/2011, Law 33/2009, indirect-tax instruments and rate (sana.sy lead UNVERIFIED), Civil Code art. 360 set-off (bunud.ai is a secondary copy), R-06 executive instructions; retention beyond Commercial Law art. 19 (read in L-1, not independently reviewed; governs commercial books only; arab-ency not reachable).
- Applicability of IFRS to unlisted Syrian entities (F-1 inconsistency; no conclusion); IAS 29 applicability and index source for Syria (iasplus lead UNVERIFIED); IAS 21 legal rate source and exchangeability for Syria.
- IAS 8, IAS 29, IAS 21, IAS 2 texts read (limits in `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md`); IAS 21 paras 19B/19C and 22, IAS 8 effective dates for supported periods, IAS 2 para 33 reversal sentence, not verified.
- Windows 10/Server lifecycle (learn.microsoft.com refused by the session proxy), Azure Key Vault, Ubuntu 24.04, PostgreSQL license redistribution: UNVERIFIED.
- Owner-arranged: screen-reader runs (V-3), native Windows/Tauri acceptance, reference VMs, Arabic terminology reviewer (RP-09), cash-voucher reference artwork (Q-UI-005).

## 5. Conflicts reported by the reconciliation (for owner awareness; none resolved silently)

Source: Part 2 of R1, R2, R3, each reported once.
- R1: Q-ACC-008 accepted default (restrict back-dating to permission holders) versus register answer "default off" for existing users (the permission code is a lead decision; only its preset grant is in section 3); Q-PRT-005 pre-existing register conflict (decided permission-aware labels versus proposed official names; kept decided default until the security review); Q-ACC-004 option B is new functionality, scope owner-reserved (D1); IFRS-based recommendations versus D-550 (no assumption that IFRS is mandatory: read as design direction only); review sources below the source hierarchy (bunud.ai, IASB project page, Deloitte IAS Plus, SANA) not treated as authority.
- R2: C1 Q-S9 versus SRS 9.1 and D-256 CQ-4/CQ-5 (scope conflict, D3); C2 Q-CDF-010 versus SRS 12 bullet 2, 19.5, 21.7 and D-024 (D4); C3 Q-CASH-004 premise outdated, 0071 already has a UNIQUE (direction, bank name, cheque number) index, a different identity needs a forward-fix migration; C4 Q-CASH-005/006 need a forward-fix of the 0071 rule function, log CHECK and forward-only trigger (outgoing Returned unreachable today); C5 D-206 wrongly cited for cheque mappings (governing: D-313 P1-A, P11, D-618); C6 Q-CASH-013 covers bank charges only, FX differences stay OPEN pending 3.18; register text fix for D-256 CQ-4/5.
- R3: Q-SEC-008 versus D-627 (no further AV provider; D5); Q-SEC-005 option A versus D-279 (4) (D6); no migration-number allocation exists, the drafts for system 0049 collide (lead allocation); Q-ADM-003 wording versus D-141 (single independent approval stays; D-212 unaffected); Q-ADM-009 "basic modules" is an interpretation of SRS 15; Q-LIC-005 re-selection limit extends D-595; Q-WIN-005 matrix (Windows 11/Server 2022-2025, Server 2019 conditional) differs from the earlier register proposal, no SRS conflict; D-569 licensing blocker unchanged.

## Appendix A: mapping of the former sittings

The former Sittings A-G (112 entries) map as: A and B (permissions, presets, accounting and business policy) are now accepted directions with conditions (section 1), their preset grants and SQL in section 3; C and D and G (SQL, protected files, activation) are section 3; E (scope and platform) is accepted directions, D5 and D6 remain; F (commercial and external) is D8 and D9 and section 4. The per-entry owner view is the register ("Reconciled" line) and [ANSWER-REGISTER.md](ANSWER-REGISTER.md) (filter Owner decision needed = Y).

## Appendix B: DP cross-reference (every DP-01..DP-25 is absorbed)
DP-01: Q-RPT-003, Q-AR-002. DP-02: Q-RPT-004, Q-CASH-014, Q-ADM-007, Q-CDF-010, Q-CDF-011, Q-PRT-002, Q-PRT-004, Q-PRT-005, Q-RPT-010, Q-CASH-010, Q-CASH-011, Q-CASH-012, Q-QA-002 (N-items and OD-PERF). DP-03: Q-RPT-005. DP-04: Q-MIG-001. DP-05: Q-MIG-002. DP-06: Q-PUR-001..Q-PUR-006, Q-PUR-008. DP-07: Q-ACC-009. DP-08: Q-INV-001. DP-09: Q-INV-007, Q-INV-008. DP-10: Q-LIC-005. DP-11: Q-ACC-001. DP-12: Q-IDN-001 (and Q-IDN-002 for the D-597 note). DP-13: Q-LIC-003. DP-14: Q-MIG-003. DP-15: Q-PUR-007. DP-16: Q-BKP-001, Q-BKP-002, Q-BKP-003. DP-17: Q-CDF-014, Q-RPT-006. DP-18: Q-WIN-001. DP-19: Q-LIC-004. DP-20: Q-SEC-002. DP-21: Q-LIC-002, Q-UPD-002. DP-22: Q-ACC-017. DP-23: Q-WIN-002. DP-24: Q-LNX-001, Q-QA-001. DP-25: Q-SEC-001, Q-BKP-004, Q-SEC-003, Q-ACC-015.

Migration-number allocation (DP package section 5) is a lead act, recorded as Q-ADM-010 (PO approval N); it must precede every exact-artifact authorization request of section 3.

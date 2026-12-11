# Consolidated owner decisions and a proposed delegation policy, 2026-12-10

Superseded as the working list by `docs/OWNER-DECISIONS-FINAL-2026-12-10.md` (kept here as history).

Status: PROPOSAL for the owner. Nothing here changes `CLAUDE.md` or any rule, and nothing is decided by this file. It consolidates (does not replace) `docs/OWNER-DECISION-PACKAGE-2026-12-09.md` (ODP-01..25), the owner answers recorded as D-524 and D-527 to D-530, `docs/RESTART-HANDOFF.md` section 4 (branch `docs/handover-2026-12-10`), `docs/PHASE-3.14-PA3-REVERSAL-DIMENSION-GUARD.md`, `docs/PHASE-3.13-SHAPE2-O2-DESIGN.md` and the PR 734 design. Not read in full (NOT VERIFIED): the D-numbers of the ODP-16..19 sub-questions and `docs/ROADMAP-AUDIT-3.16-3.27-2026-12-10.md`. Accounting references: `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` (AR-n) and `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md`; IFRS applicability to unlisted Syrian entities stays unresolved (F-1, R-01).

## Part 1. Classification

Classes: A owner-reserved; B routine, agents decide under D-048; C already resolved by an approved reference or decision.

### A. Owner-reserved, ordered by unblock value

| # | Question (one line) | Recommendation | If it waits | Blocks |
|---|---|---|---|---|
| A1 | Authorize the exact SQL of the next company migration 0067, and in which order (PA-3, S5, Shape-2)? Each needs its own exact-SQL authorization (Class B). | Present one at a time. First S5 receipt valuation once its generator `--check`, money-decimals guard and header fix are done (it unblocks the most); PA-3 second; Shape-2 O2-2/O2-3/O2-7 last. | The migration number stays unallocated; 3.15 S5 to S12, then 3.16 and 3.17, stay behind it (D-552 priority). | 3.15 (then 3.16, 3.17), 3.13 O2-4 |
| A2 | Q-S5-1: confirm that the rounding residue of a short-closed line is NOT invented into stock or GRNI (D-201). | Accept (design review M-1 reading). | S5 cannot be authorized. | 3.15 S5 |
| A3 | PR 736 tier semantics for cash approval: keep additive (an approver needs EVERY matching role-bound policy), or "highest-minimum matching policy wins", or per-policy tier groups? | No recommendation exists in the sources and none is made. Until decided, additive stays and fails closed. | Cash approval cannot be activated; D-214 stays closed anyway. | 3.14 approval activation, 3.17 cash allocation |
| A4 | D-214: open financial posting for cash and bank (needs independent accounting and security reviews recorded). | Do not open until A1 (PA-3), A3 and the PA-7 preset are done and both reviews are recorded. | Vouchers and transfers stay unusable for posting. | 3.14 S2b/S3b, 3.17 payments |
| A5 | PA-3a: dimension guard for reversals, option A (no migration, recorded residual) or B (authorize 0067 as drafted). PA-3b: guard EVERY reversal (recommended) or cash families only. PA-3c accept the superuser-disables-triggers residual. PA-3d (if B) compare line description? | A until D-214 is about to open, then B; PA-3b every reversal; PA-3c accept; PA-3d no (a label). | Reversal dimensions stay unguarded (recorded residual). | A4, 3.14 PA-3 |
| A6 | Shape-2 activation gates. OQ-1: may a HELD approved shape-2 invoice be cancelled with reason, number voided, and re-issued? OQ-2: keep conditional-right cases Pending (B) or design a two-step contract-asset path (A)? OQ-3: adopt the P-2 close blocker (evidenced deliveries must be invoiced inside the control period)? S4d-8 Q3 is B-class (see below). | OQ-1 yes (limited, audited, SoD); OQ-2 B for Release 1; OQ-3 as designed (A). Recommendations are the design's own. | Shape 2 stays inactive; cross-period shape-2 periods stay unclosable (fail-closed). | 3.13 O2-4 and activation |
| A7 | P-SOD single-user companies: (a) keep the attestor-differs-from-approver rule, (b) limit it to recovery only, (c) audited per-company owner exemption. | (a) (the team default); (c) only on request. | None: (a) is the safe default. | Shape-2 activation only |
| A8 | PA-2 overdraft facility (not modelled), 3.8C ODP-18 Q-R7 (needs a separately reviewed design), ODP-22 data migration and opening balances (12 topics, also P1-15/OR-22, R5-OD3/4/5). | Answer when the phase becomes next; defaults in ODP are safe. | ODP-22 blocks 3.27 only. | 3.27, 3.8C Q-R7 |
| A9 | ODP-07 (third parent for tracking entries, OQ-8), ODP-09, ODP-10, ODP-11, ODP-15: direction approved, the EXACT protected change (guard replacement or migration SQL) still needs authorization when presented. | Present each as an exact diff, one at a time. | Stocktake net posting, tax wiring, category values, the guard gap. | 3.13 S4a part 2 and S4d-7, 5k |
| A10 | ODP-23 / ODP-24 (independent approver identity; V-13 professional Syrian validation) and R-01 (IFRS applicability), IFRS 9 / IAS 32 gaps, ODP-01 text for protected gates. | Arrange the professional validation now: it is the long pole for commercial release. | Commercial release stays blocked; no code is blocked. | Release only |
| A11 | PR 704 residual risk (one person controlling both administrator identities) is ACCEPTED subject to the procedural controls in `docs/DEVELOPMENT.md`; any material SQL change needs renewed authorization. | Nothing to answer; listed so it is not re-asked. | None. | none |

### B. Routine decisions the agents take under D-048 (recommended default)

| Item | Default |
|---|---|
| S4d-8 Q3 / OR-6 (new revenue attempt after a reversed journal) | A: no new attempt; correction is a separate dated manual entry (D-327; IAS 8.41-42). Owner only if B is wanted. |
| P-ATTEST permission `company.commercialaccounting.attest`, granted to no preset (D-554) | As recorded. |
| ODP-16/17/18 (3.16, 3.17, 3.8C) sub-questions without a stated owner class | The accepted defaults of the ODP; each phase keeps its ROADMAP prerequisites. |
| ODP-25 optional objections (OR-3/4/5/6 B) | No answer needed; A stands. |
| PA-4 (rejection back to draft), PA-8 (offline review recording), PA-7 preset DRAFT, PKG-WIN-04, performance follow-ups, review-record batching | Drafting and design proceed; any SQL stays Class B (needs A1-style authorization). |
| Medium findings that stay open on a PR | Fix or record with a follow-up (existing Per-task rule). |

### C. Already resolved (cite; do not re-ask)

ODP-01 (D-354, Class B migrations keep individual authorization), ODP-02 (revenue at transfer of control, IFRS 15.31/38, D-527; AR playbook), ODP-03/04/05 (least-privilege presets, separate recover and resolve permissions, re-creator differs from approver and poster, D-528), ODP-06 / migration 0064 (D-524, merged; Q-A..Q-H fail-closed), ODP-08, ODP-12/13/14 (margin exception, cost sealed at approval, same-purchase bonus, IAS 2.10-11), ODP-19 (retention keeps records until a legal basis is verified), ODP-20/21 (IAS 21 retranslation; informational columns never affect valuation), system 0045 and company 0066 (authorized and merged), the OR-2 (ii)-(iv), OR-3 to OR-5, OR-8, OR-17 items, and the template-database design (PR 665). Sources: `docs/DECISIONS.md` D-471, D-472, D-524, D-527 to D-530; `docs/AUTONOMOUS-PROGRESS.md` top block.

## Part 2. Proposed approval delegation policy (PROPOSAL, NOT ACTIVE)

This is a proposal only. Until the owner adopts it in a recorded instruction and a reviewed PR changes the governing documents, every existing rule in `CLAUDE.md` governs unchanged. Adopting it would itself change `CLAUDE.md`, a never-self-merged file, so it needs the owner's explicit instruction.

### Risk tiers

| Tier | Scope | Who approves |
|---|---|---|
| T0 | Documentation, tests that only add coverage, UI built from approved references, design drafts, review records | Autonomous (existing merge gates, independent review) |
| T1 | Additive inert backend (no migration, no behavior until a flag or permission is granted, fail-closed) | Autonomous with independent full-diff review by a separate agent and exact-head CI |
| T2 | Routine configuration defaults and technical choices with no accounting effect | Autonomous, recorded in `docs/DECISIONS.md` (as D-048 today) |
| T3 | Migrations and SQL (company or system), guard replacements, new data constraints | Owner: exact-SQL authorization (sha256 of the generated file), plus independent database-safety review |
| T4 | Accounting policy, valuation, revenue or cost recognition, posting activation (D-214), IFRS applicability | Owner, always |
| T5 | Security, RBAC presets and grants, licensing, SoD exemptions, protected CI files (`CLAUDE.md`, `tools/verify/**`, `verification.yml`, `required-checks.json`, CODEOWNERS, secret-scan allow-list), `main` protection and rulesets, production deployment | Owner, always |

### Owner-reserved forever (never delegable)

Accounting policy and valuation changes; SQL/migration authorization; activating any posting or recognition path; relaxing any security control or SoD rule; licensing and commercial scope; protected files and main protection; production data, deploy and release; deleting or rewriting remote history; professional validation claims (V-13); anything that lowers a test count or weakens a gate.

### Possible delegation, only if the owner chooses

- Within T3, an owner could delegate ONLY the authorization of a migration that is byte-for-byte a documented additive pattern (a new table or column, no function replacement, no data change), after the independent database-safety review is recorded and the exact sha256 is in the PR. Function replacements and guard changes (ODP-09/10/15) stay T3-owner.
- Bundling: the lead presents all T3/T4/T5 items as ONE package per week with the recommendation, instead of one question per item.

### Safeguards, audit trail, rollback

- Safeguards: independent full-diff review by a separate agent (Opus for accounting, security, architecture); exact-head CI via `verify-head.js`; fail-closed default until activated; the lead never self-approves a tier above its own; a decision made on a doubtful tier is escalated to the higher tier.
- Audit trail: every tiered decision is a row in `docs/DECISIONS.md` with tier, rationale, alternatives, reviewer and exact SHA; escalations stay once in the owner-decision register of `docs/INTEGRATION-STATUS.md`; delegated migration authorizations list the sha256.
- Rollback: T0 to T2 by revert PR; T3 migrations are permanent (the loader refuses DROP), so correction is a new additive migration, which is why T3 keeps owner authorization; any activation flag can be switched off to restore fail-closed behavior; the owner may withdraw a delegation at any time by a recorded instruction, after which the tier reverts to owner approval and open items are re-presented.

Comments, issue text and agent messages never grant tier authority; only the owner's direct session message and the committed documents do.

## Part 3. Migration authorization queue (added 2026-12-10, lead; every item is local work already blocked ONLY on this)

One answer per row unblocks the listed work. SQL sketches (no migration files exist) are in the cited docs. Suggested order = unblock value. All items are Class B (owner exact-SQL authorization) unless marked.

| # | Migration / decision | Unblocks | Sketch location (branch) |
|---|---|---|---|
| 1 | Company: `due_date` + `terms_days_sealed` on `commercial_documents`, seal-once (plus Q-R11, Q-R1 option 1) | 3.17 P-TERMS, R1, R2 (then 3.23(d), 3.21 commercial) | docs/PHASE-3.17.md (feature/3.17-pfx) |
| 2 | Company: 3.15 S5 goods receipt valuation (PR 734 draft, Q-S5-1) | 3.15 S6-S12, 3.23(c), 4.x purchase screens | PR 734 |
| 3 | Company: 3.16 S1 foundation | 3.16 S2-S4, B2-B6, 3.17 sales half | docs/PHASE-3.16.md |
| 4 | Company: 3.17 R3 allocation records (Opus Critical) | 3.17 Block B, 3.18 realized FX, 3.19 links | docs/PHASE-3.17.md |
| 5 | Company: 3.19 cheque register/transition/audit + per-company policy (D-550/R-01 legal evidence) | 3.19 register, 3.20(cheque match) | docs/PHASE-3.19.md (feature/3.18-fx-arith) |
| 6 | Company: 3.14 PA-3 dimension guard (PA-3a A/B, PA-3b scope) | 3.14 close-out | docs/drafts (PR 724) |
| 7 | Company: 3.12 per-company limits, per-attachment scan state, quarantine release/purge (+ retention decision) | 3.12 close-out | docs/PHASE-3.12-QUOTA-SCAN.md |
| 8 | System: 4.1 S5 security_notice + EnrolmentRequired (placement M-C/M-D, SMTP/webhook shape), S6 unique `is_emergency`, S7 installation id + DR key registry + nonce tables | 4.1 S5-S8, 4.3 slice 7 | docs/PHASE-4.1.md section 12 (feature/b9-platform) |
| 9 | Decision (not SQL): DR-token signature scheme: Ed25519 via new dependency, or ECDSA P-256 in the BCL (recommendation: ECDSA P-256, no new dependency) | 4.1 S7 | docs/PHASE-4.1.md section 12 |
| 10 | Numbering: first authorized company migration takes 0067; system 0046 | all above | docs/INTEGRATION-STATUS.md |

Also open (non-SQL, from reports): PR 736 tier semantics; tax report: net returns against invoices?; cost-centre summary: roll descendants into parents?; 3.23(a); fx exact-rate-equality (P-FX) vs tolerance; base-currency documents without a stored rate (P-FX).

Additional rows from B6 (sketches in docs/PHASE-3.20-3.22-B6-NOTES.md, branch feature/b6-cash-recurring-ib): 11) company: 3.20(a) reconciliation sessions, 3.20(c); 12) company: 3.21 recurring run ledger (template, cycle) idempotency table; 13) company: 3.26(a) print templates; 14) decision: 3.22(a) clearing-account mapping and approver (AR-35).

## Part 4. Owner decisions received 2026-12-10 (recorded once)
- Q-S5-1 APPROVED: on short-close of a PO line retain the recorded receipt valuation; no extra inventory/GRNI movements to allocate rounding residue; S6 invoice matching handles the discrepancy under an approved accounting policy (if none is approved, S6 stays fail-closed with one recorded question). S5 local implementation + exact Class B migration authorization package in preparation (branch feature/3.15-s5-local); the migration is NOT authorized until the owner approves the package. D-214 not activated.
- GitHub-verified: PR 662 merged (c3aee966), PR 682 merged (31f42ac6), PR 672 closed without merge (measured gain below the 10% threshold). All three are REMOVED from the blocker list; row 2 of Part 3 (3.15 S5) is now "package in preparation" instead of "waiting for decision".

## Part 5. 3.15 S6 supplier-invoice rounding tolerance (recommendation, NOT ACTIVE, needs owner approval)
**Status: NOT ACTIVE.** Nothing below is implemented or approved. Until the owner approves, S6 stays FAIL-CLOSED: any difference between the supplier invoice and the retained receipt valuation is refused (`value_differs_from_receipt_valuation`; PHASE-3.15.md S6 row, Q-P3 default "refuse a difference"). Context: Q-S5-1 (Part 4) retains the recorded receipt valuation of a short-closed PO line and moves nothing for the residue; the S5 package (branch `feature/3.15-s5-local`, section 4) recorded that no approved policy covers a rounding discrepancy at invoice matching.

### 1. Classification rules (evaluated in this order; only class R can ever be tolerated)
- X exchange rate or currency differs from the receipts: refuse (`fx_difference_not_supported` until 3.18; AR-20 basis, PHASE-3.15.md S6).
- Q quantity invoiced differs from the quantity received/remaining, or exceeds it (overbilling): refuse.
- P unit price differs from the sealed PO/receipt price (price variance): refuse; Q-P3 allows a price-variance account only if the owner allows one, which is a separate decision, not this one.
- T tax code, rate or tax amount differs from the sealed tax snapshot recomputed on the invoice net: refuse (AR-11, OR-19; tax rounding is PENDING-EVIDENCE).
- R rounding: all of the following hold: same party, currency, rate; same quantity; unit price equal to the sealed price; tax rule equal; and the net difference arises ONLY from the independent rounding scales (sealed `LineNet` rounded to pricing MoneyDecimals versus the valuation rounded to base minor units; S5 package section 3) or from supplier-side rounding of line net, and |difference| is within the limits in section 2. Anything else is class P and refused.

### 2. Recommended policy (all limits configurable, default OFF)
- Company setting `PurchaseInvoiceRoundingTolerance`, default OFF (equivalent to exact match). Enabling is a versioned, independently approved setting (same pattern as the purchase accounting mapping, PHASE-3.15.md line 51), never silent.
- Limits when ON: at most 1 minor unit of the BASE currency per invoice line and at most 1 minor unit per document (the document limit applies to the sum of the absolute line differences); evaluated per invoice and never cumulative across invoices or receipts; a partial invoice residual is carried by the deterministic residual to the final invoice (D-204), not by the tolerance. Hard maximum in code 1 minor unit per line and per document; the setting may only lower it.
- Approval: enabling the policy and mapping the account needs the company's approver role plus the independent second approver (maker-checker); the owner decides the default posture for HASM. Each tolerated invoice posts automatically only inside the limits; outside them it is refused with no override.
- Audit: every tolerated difference records invoice, receipt line, signed difference, limit applied, policy version and actor in the audit trail and on the journal line; a report lists all rounding differences per period.

### 3. Journal treatment (illustrative, hypothetical figures; arithmetic only)
Needs a dedicated "purchase rounding difference" account mapped per company in the versioned purchase accounting mapping; NO preset account code is invented, no version means refusal.
- JOD (3 decimals): retained receipt valuation 33.333 (GRNI), supplier invoice 33.334 (net, tax 0 for clarity): Dr GRNI 33.333 / Dr Purchase rounding difference 0.001 / Cr Supplier control 33.334. Balanced: 33.334 = 33.334.
- Opposite direction, invoice 33.332: Dr GRNI 33.333 / Cr Supplier control 33.332 / Cr Purchase rounding difference 0.001.
- Effect on inventory: none. Valuation stays at 33.333 (Q-S5-1); the difference never touches inventory or the stock ledger (no stock in S6). GRNI clears to exactly zero at the matched received value, as AR-20 requires ("exact GRNI zero at matched total"); the difference is the only item outside GRNI.
- Tax interplay: the tolerance covers the net goods value only. Input tax is recomputed by the sealed tax policy on the invoice net with the configured rule; a tax amount that differs from that recomputation is class T and refused. Example: net 33.334 at a hypothetical 10% gives 3.333 under half-away-from-zero (the engine's `CostingMath` and pricing rule); a supplier tax of 3.334 is refused. No tax rounding rule is approved (PENDING-EVIDENCE).

### 4. Supporting references and honest gaps
- AR-20 (invoice difference not automatically expensed or capitalized; follow the approved variance/valuation policy; unsupported differences refused); AR-11 and OR-19/P1-10 (tax rounding PENDING-EVIDENCE, explicit configured rule); OR-2/P1-3 and the 100/33.33/33.34/33.33 example (cumulative allocation, residual reconciled, no silent adjustment); IAS 2 paras 10-11 (cost of purchase) as read in ACCOUNTING-STANDARDS-AND-REFERENCES.md.
- Gap: no approved reference prescribes an invoice-matching rounding tolerance, a tolerance size or a rounding-difference account. No IFRS text read contains a rounding rule (OR-2 update 2026-12-08). The 1-minor-unit limit and the account approach are the team's engineering proposal for materiality control, not a standard or approved rule. Legal or tax treatment in Syria of such differences: no approved reference.

### 5. Alternative: exact match only (current fail-closed default, my recommendation if the owner prefers zero new policy)
S6 accepts only an invoice equal to the retained valuation; the supplier issues or corrects the invoice at the valued amount (S5 package recommendation). No new account, no new setting. Consequence: invoices that differ by even 0.001 are refused and need a supplier correction or a manual accounting treatment outside S6, which may delay GRNI clearing on short-closed lines and on companies whose pricing decimals differ from base minor units (those cannot value receipts at all until aligned).

### 6. Decision requested (one choice)
(A) keep exact match only (default, nothing to build); or (B) approve the controlled tolerance above (default OFF, 1 minor unit per line and per document, dedicated mapped account, maker-checker, full audit). Until the owner answers, A applies.

## Part 6. S6 option B APPROVED (owner decision 2026-12-10, recorded once)
Product-policy design approved as an OPTIONAL capability: exact match stays the default, tolerance disabled by default; at most one base-currency minor unit per line and per document, with no accumulation or offsetting of several discrepancies to get under the limit; only demonstrably genuine rounding differences (never price, tax, quantity, overbilling or exchange-rate differences); maker-checker approval; complete audit trail; dedicated per-company mapped purchase rounding-difference account, no hardcoded code; inventory valuation preserved, GRNI cleared correctly, journals balanced. NOT a confirmation of jurisdiction-specific legal/tax compliance: activation stays restricted where that compliance is not established. NOT an authorization of any protected SQL migration, protected CI change or D-214 activation (the S6 settings/mapping tables need their own exact-SQL authorization later). S6 implementation proceeds locally and inert once S5 is authorized.

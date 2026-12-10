# FINAL owner decision package, 2026-12-10

Status: PROPOSAL for the owner; nothing here is decided, activated or changes `CLAUDE.md`. It consolidates every still-open owner-reserved item and supersedes, as the working list, `docs/OWNER-DECISION-PACKAGE-CONSOLIDATED-2026-12-10.md` (Parts 1-6, kept as history) and `docs/OWNER-DECISION-PACKAGE-2026-12-09.md`. Reference ids: AR-n = `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md`; D-n = `docs/DECISIONS.md`. "none approved" means no approved accounting source covers the question; IFRS applicability to unlisted Syrian entities is unresolved (R-01).

Sources read for this file: the consolidated package; `docs/PHASE-3.13-S4D-8-RECOVERY-DESIGN.md` (origin/feature/3.13-s4d8-r2); `docs/PHASE-3.15-S5-MIGRATION-AUTHORIZATION-PACKAGE.md` (origin/feature/3.15-s5-local); `docs/PHASE-3.17-DUE-DATE-MIGRATION-AUTHORIZATION-PACKAGE.md` and `docs/PHASE-3.17.md` (origin/feature/3.17-pfx). NOT VERIFIED: the 3.16 S1 draft (branch `origin/feature/3.16-sales-local` does not exist yet), the 3.19, 3.12 and B6 sketches (taken from the consolidated Part 3), the 3.23 questions (taken from its "also open" list), the D-numbers of ODP-16..19.

## Already decided (listed once, not open)
- DONE: S6 option B approved 2026-12-10 (optional tolerance, off by default; its settings/mapping SQL still needs its own exact-SQL authorization, see S1 note). DONE: Q-S5-1 approved (retain receipt valuation, no residue invented into stock or GRNI).
- Resolved and removed: PR 662 merged, PR 682 merged, PR 672 closed. Everything in consolidated Part 1 class C (ODP-01..06, 08, 12..14, 19..21, 0045, 0066) stays resolved.

## 1. Needs exact-SQL authorization (protected; each presented individually later, with its sha256)
Presented one at a time; none is authorized by this table. A "yes" here means "present the exact SQL", never "apply".

| ID | Question | Options | Approved accounting reference | Recommended answer | Affected phases | Consequence of waiting |
|---|---|---|---|---|---|---|
| S1 | Authorize company 0067: 3.15 S5 goods-receipt valuation (package ready, generator `--check`, money-decimals guard, header fix pending) | authorize exact diff / change first | D-201 and Q-S5-1 (approved); AR-20; IAS 2.10-11 | Present first: it unblocks the most. Fail-closed guard (pricing decimals must equal base minor units) needs no policy answer | 3.15 S6-S12 (S6 option B tables need their own SQL later), 3.16, 3.17, 3.23(c) | 3.15 S6 onward, then 3.16/3.17 purchase-side, stay behind it; migration number stays unallocated |
| S2 | Company due-date migration (file named 0069; renumber by merge order): `due_date` + `terms_days_sealed` on `commercial_documents`, additive, drops on draft, CHECK date + days; plus Q-R11 (seal at approval from party `TermDays`) and Q-R1 option 1 (party ledger derived from documents and allocations, no journal column) | authorize / Q-R1 option 2 (journal-line party column: guarded-schema change, NOT planned) | none approved (SRS 10 requires party statements; no source fixes attribution) | Authorize as drafted; Q-R11 yes; Q-R1 option 1 | 3.17 P-TERMS, R1, R2; then 3.21 commercial, 3.23(d) | 3.17 ageing and statements stay unbuilt ("no due date") |
| S3 | 3.16 S1 sales foundation migration (draft not yet on origin: NOT VERIFIED) | present when the draft exists | none approved for sales posting; D-214 closed | Present after S1 and S2 | 3.16 S2-S4, B2-B6, 3.17 sales half | Sales phases stay unbuilt |
| S4 | 3.17 R3 allocation records (Critical, Opus review; gated by Q-R2) | authorize / revise | none approved (settlement allocation); AR-20 context | Present after S2 | 3.17 Block B, 3.18 realized FX, 3.19 links | Allocations, realized FX, cheque links wait |
| S5 | PA-3 reversal dimension guard (0067 as drafted). PA-3a: A no migration with recorded residual, or B authorize; PA-3b: guard EVERY reversal or cash families only; PA-3c accept the superuser-disables-triggers residual; PA-3d (if B) compare line description | A/B; every/cash; accept/reject; yes/no | none approved (dimension integrity is an engineering control) | A until D-214 is about to open, then B; every reversal; accept; no (a label) | 3.14 close-out, P2 (D-214) | Reversal dimensions stay unguarded (recorded residual) |
| S6 | 3.19 cheque register/transition/audit + per-company policy (legal evidence, D-550, R-01) | authorize / wait for legal evidence | none approved (Syrian cheque law not evidenced) | Present after R-01 evidence; keep behind S4 | 3.19, 3.20 cheque match | Cheque register unbuilt |
| S7 | B6 sketches: 3.20(a) reconciliation sessions, 3.20(c), 3.21 recurring run ledger (template, cycle) idempotency, 3.26(a) print templates | authorize each | none approved | Present each after its parent phase merges | 3.20, 3.21, 3.26 | Those slices stay unbuilt |
| S8 | 3.12 per-company limits, per-attachment scan state, quarantine release/purge (+ retention decision) | authorize / revise | none approved (ODP-19: retention keeps records until a legal basis is verified) | Present with the retention default of ODP-19 | 3.12 close-out | 3.12 stays open |
| S9 | System migrations for 4.1: S5 security_notice + EnrolmentRequired (M-C/M-D placement, SMTP/webhook shape), S6 unique `is_emergency`, S7 installation id + DR key registry + nonce tables (first system number 0046) | authorize individually | none approved (security design, not accounting) | Present S6 first (smallest), S7 after P9 | 4.1 S5-S8, 4.3 slice 7 | 4.1 stays partial |
| S10 | Shape-2 O2-2/O2-3/O2-7 SQL, and the exact protected diffs of ODP-07 (third parent for tracking, OQ-8), ODP-09, 10, 11, 15 (guard replacements) | present each exact diff | IFRS 15.31/38 (D-527) for shape 2; none for the guard diffs | Last in order; one at a time | 3.13 O2-4, S4a part 2, S4d-7, 5k | Stocktake net posting, tax wiring, category values wait |

Numbering: the first authorized company migration takes 0067, system 0046; later files renumber by merge order (`docs/INTEGRATION-STATUS.md`).

## 2. Policy / accounting decisions (owner-reserved)

| ID | Question | Options | Approved accounting reference | Recommended answer | Affected phases | Consequence of waiting |
|---|---|---|---|---|---|---|
| P1 | PR 736 cash-approval tier semantics | additive (approver needs EVERY matching role-bound policy) / highest-minimum matching policy wins / per-policy tier groups | none approved | No recommendation exists in the sources and none is made; additive stays and fails closed meanwhile | 3.14 approval activation, 3.17 cash allocation | Cash approval cannot be activated |
| P2 | D-214: open financial posting for cash and bank | open after prerequisites / keep closed | none approved for activation; reviews must be recorded | Do not open until S5 (PA-3), P1, the PA-7 preset and both independent reviews are recorded | 3.14 S2b/S3b, 3.17 payments | Vouchers and transfers unusable for posting |
| P3 | S4d-8 R3 Q9: creator of a recovered revenue journal | keep creator = approver, recovering actor audited (D-348 (2)) / creator = recovering actor | IFRS 15.31/38 (D-527); D-348 | Keep D-348 (2) (adopted fail-closed default) | 3.13 S4d-8 R3 | R3 builds with the default; a change later costs rework |
| P4 | S4d-8 R3 Q10: which mapping version governs a recovered revenue when the COGS leg was drafted under an older version | A refuse on mismatch / B COGS-leg version governs / C current version governs and mismatch recorded | none approved | A for Release 1 (no rule invented) | 3.13 S4d-8 R3 | Recovery after a later mapping with a COGS leg stays refused |
| P5 | S4d-8 R3 Q4: permission names and separation (class B resolution) | A `company.commercialaccounting.recover` + `.resolve`, catalog-only, granted to no preset, approver may not resolve own document / B reuse `.approve` / C one `recover` code with four-eyes | none (security design); D-554 pattern | A (names confirmed as written; no preset grant) | 3.13 S4d-8 R3 | R3 cannot pin the permission code in `PermissionCatalog` and its tests |
| P6 | Shape-2 gates: OQ-1 cancel a HELD approved invoice with reason, number voided, re-issue; OQ-2 conditional-right cases Pending (B) or two-step contract-asset path (A); OQ-3 P-2 close blocker (evidenced deliveries must be invoiced inside the control period) | yes/no; B/A; as designed/other | IFRS 15.31/38 (D-527); IAS 8.41-42 for corrections | OQ-1 yes (limited, audited, SoD); OQ-2 B for Release 1; OQ-3 as designed | 3.13 O2-4, shape-2 activation | Shape 2 stays inactive; cross-period shape-2 periods stay unclosable |
| P7 | 3.23: do net returns reduce the invoice in the tax report? | net returns against invoices / report gross, returns separately | none approved (tax rounding PENDING-EVIDENCE, AR-11) | Show invoices and returns separately, no netting, until a tax reference is approved | 3.23 tax report | Tax report shape unfixed |
| P8 | 3.23: cost-centre summary rolls descendants into parents? | roll up / flat | none approved | Roll up, with a flat column shown (presentation only, no posting effect) | 3.23 cost-centre report | Report shape unfixed (low) |
| P9 | 4.1 S7 DR-token signature scheme | Ed25519 via a new dependency / ECDSA P-256 in the BCL | none (security design) | ECDSA P-256, no new dependency | 4.1 S7 (S9) | S9 DR SQL cannot be finalised |
| P10 | P-FX: exact rate equality vs a tolerance; base-currency documents without a stored rate | exact / tolerance; reject / rate 1 | IAS 21 (ODP-20 retranslation resolved); tolerance none approved | Exact equality; base-currency documents rate 1 recorded explicitly | 3.17 FX, 3.18 | FX matching stays strict (safe) |
| P11 | 3.22(a) clearing-account mapping and approver | company mapping + maker-checker / other | AR-35 | As AR-35 reads; mapping per company, no preset code | 3.22 | 3.22 waits |
| P12 | P-SOD for single-user companies | (a) attestor differs from approver / (b) recovery only / (c) audited owner exemption | none (control design) | (a); (c) only on request | Shape-2 activation | None: (a) is the safe default |
| P13 | Later-phase owner topics: PA-2 overdraft facility, 3.8C Q-R7, ODP-22 data migration and opening balances (12 topics), 3.17 Q-R2..R4, R6 | answer when the phase is next | none approved | Defaults in the ODP are safe; answer when next | 3.27, 3.8C, 3.17 B3-B6 | ODP-22 blocks 3.27 only |
| P14 | Professional validation: ODP-23/24 (V-13 Syrian validation), R-01 IFRS applicability, IFRS 9 / IAS 32 gaps | arrange now / later | none approved | Arrange now: long pole for commercial release | Release only | Commercial release blocked; no code blocked |

Not open: PR 704 residual risk (one person controlling both administrator identities) is accepted under `docs/DEVELOPMENT.md` controls.

## 3. Routine technical decisions agents will take unless the owner objects (D-048)

| Item | Default taken |
|---|---|
| 3.17 Q-PT-1 which date is "the invoice date" | Document date (implemented; the CHECK ties the sealed date to it) |
| 3.17 Q-PT-2 sealing columns generic or per type | Generic columns (implemented) |
| 3.17 Q-PT-3 as-of ageing before dated allocations | Uses the CURRENT allocated total; a historical as-of report waits for R3 |
| 3.17 Q-PT-4 sign convention and base totals in R2 | Caller supplies the signed amount; document-currency rows only until type registrations |
| 3.17 Q-PT-5 ageing bounds 30/60/90 storage | Display configuration (report parameter); no accounting effect |
| S4d-8 Q3 / OR-6 new revenue attempt after a reversed journal | No new attempt; separate dated manual correction (D-327) |
| P-ATTEST permission `company.commercialaccounting.attest` | Granted to no preset (D-554) |
| ODP-16/17/18 sub-questions without an owner class; ODP-25 optional objections | The ODP accepted defaults; A stands |
| PA-4, PA-8, PA-7 preset DRAFT, PKG-WIN-04, performance follow-ups, review-record batching | Draft and design proceed; any SQL stays in section 1 |
| Medium findings open on a PR | Fix or record with a follow-up (Per-task rule) |

## What one answer unblocks (three lines)
1. Answer "present S1 (3.15 S5 0067) for exact-SQL authorization" once: it releases 3.15 S6-S12 and then 3.16/3.17; with S2 (due date, Q-R11, Q-R1 option 1) it releases the 3.17 reports.
2. Answer P1 (tier semantics), then P2 order (S5 PA-3 before D-214): it releases cash approval and the cash half of 3.14/3.17.
3. Answer P3-P6 as recommended in one line ("accept the recommendations"): it releases 3.13 S4d-8 R3 and the shape-2 gates; start P14 professional validation now (long pole).

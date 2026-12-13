# Owner decision package, 2026-12-13 (DRAFT, consolidated; nothing here is decided)

SUPERSEDED by `docs/OWNER-DECISION-REPORT-2026-12-13.md` (re-verified report; rows A-1..A-5, P-4, T-1, N-1 and X-3 below are already decided or within the lead's authority).

Status: compiled from existing records only (base `origin/main` `0077a055`; refreshes `docs/OWNER-PACKAGE-2026-12-12.md` from `origin/docs/owner-package-2026-12-12`). It decides nothing, invents no accounting rule and changes no protected file. "Recommendation" repeats what a cited record states; it is labelled "recommendation, not a decision"; "none recorded" means the sources name none. Every item stays fail-closed until answered. Sources on unmerged branches are branch-qualified. Trust GitHub over this text. Reply with one letter per row id.

## Dropped as already answered or authorized (verified in the repository)
* Company 0071, 0073, 0075 and system 0046-0048, company 0067-0070: exact SQL AUTHORIZED 2026-12-11 (`docs/INTEGRATION-STATUS.md` row OWNER-2026-12-11-MIGRATIONS-BATCH3; `docs/MIGRATION-AUTHORIZATION-INDEX-2026-12-11.md` section 9); 0046-0048 and 0067-0071 merged with PR 745 (RESTART-HANDOFF on `origin/batch/9-local`). 0073/0075 cannot integrate until 0072/0074 are authorized (the loader refuses gaps).
* P1-1, P1-2, P1-3, P1-4: ANSWERED 2026-12-07, option A each (`docs/OWNER-DECISION-PACKAGE-LATEST.md`, D-471). Only P1-1R (reconciliation of the recognition date, same file) is still listed there as a question; its current status is NOT VERIFIED here.
* OWNER-S4D-6-ZERO-VALUE: ANSWERED 2026-12-03, option 2 (INTEGRATION-STATUS lines 429-433).
* 3.17 R4 credit-limit warn-only: approved default (D-530 ODP-17 = A); only a technical seam choice remains (row T-1).

## Answer sheet (grouped: unblocks the most work first)
| id | question | options | recommendation (not a decision) | unblocks |
|---|---|---|---|---|
| M-1 | Authorize exact SQL company 0072 rev8 (hash below) incl. Q3: scanner OFF serves legacy files unscanned as built, or refuses | A authorize as built; B authorize with refuse; C refuse | none recorded | 0072 then 0073-0075 batch (4 migrations), 3.12 remainder, b6/3.20/3.21 drafts |
| M-2 | Authorize exact SQL company 0074 rev5 (hash below) | A authorize; B refuse | none recorded | same batch as M-1 (0073/0075 stuck behind it) |
| A-1 | 3.13 S4d-8 R3 permission names Q4 | A `recover` + `resolve`; B reuse `approve`; C one `recover` + four-eyes | A (design section 14) | R3, then R4/R5/R7 |
| A-2 | 3.13 Q9 creator of recovered journal | A approver (adopted); B recovering actor | A | R3 |
| A-3 | 3.13 Q10 mapping version mismatch | A refuse (adopted); B COGS-leg version; C current version, recorded | A | R3 |
| A-4 | 3.13 Q1 / Q2 class B documents | Q1 A nothing / B audited accountant split / C see doc; Q2 A no / B yes | Q1 A, Q2 A | R5 (B needs its own migration) |
| A-5 | 3.13 Q-E cross-period/delivery revenue evidence or exemption | see design 15.10 | none recorded | S4d-8 activation (R7) |
| S-1 | 3.15 S6 Q-S6-2 expected tax source (and V-18) | A DB enforces; B app + journal check | none recorded | S6 authorization/wiring |
| S-2 | 3.15 S6 Q-S6-1, -3..-7, Q-NEW-A/B | see section 3 | Q-S6-1: (b) | S6 SQL authorization (rev 5) |
| S-3 | V-17 stranded GRNI units under the caps | A handling rule; B accept as stranded; C other | none recorded (tracker row only) | S8 wiring |
| Z-1 | S3E-ZERO-AMOUNT-2026-12-04 zero-valued stock receipt | A keep refused; B define a zero-cost rule | A (register row) | S3e leaves WIP |
| L-1 | L4a licensed over limit | A writes refused beyond limits; B current behaviour; C whole install read-only | A (register row) | L4b wiring |
| P-1 | Protected CI SA-04/SA-05 (diffs now prepared) | A authorize one protected PR; B refuse | direction approved in principle | pinned actions, dependabot, cargo audit gate |
| P-2 | V-14 MigrationGuard L-1/L-2 | A instruct; B leave | none recorded | guard hardening |
| P-3 | Licensing tests CI patch + step2 | A authorize; B refuse | none recorded | required licensing check |
| P-4 | Local SDK operating model protected texts | A approve; B refuse | none recorded | optional local workers |
| U-1 | UI A8 navigation 240 vs 182; tool column 320 vs 205 | A R3 values; B R5 values | none recorded | A8 (BLK-O) |
| U-2 | L1-ACT activity placement | A History tab; B above tabs | none recorded | 6 document screens aligned |
| U-3 | L3-CLIP-L1 28vh cap | A keep; B raise/remove; C compact calculator | none recorded | no-clipping gate |
| U-4 | CV-REF cash voucher reference | A supply artwork; B accept production-only | none recorded | design fidelity evidence |
| U-5 | A13 known-gaps pins | owner applies `ci-change-approved` | none recorded | pin removal commit |
| X-1 | 5.2 audit follow-ups M-1/M-2/M-3, L-1..L-3 | see section 5 | M-1 B, M-2 A, M-3 C | 5.2 close-out |
| X-2 | 4.1 S5 mark-read INSERT grant | owner chooses form | none recorded | NC-S4, mark-read |
| X-3 | Cloud PG wrapper accepts shallow checkout | A confirm; B require full clone | none recorded | nothing blocked (acceptance only) |
| T-1 | 3.17 R4 warn-only record target | lead decides under D-048 if no migration/protected file; else owner | none recorded | R4 |
| N-1 | 365-day key-rotation advisory (D-584, PR 766) | no decision needed unless a binding period is wanted | n/a | nothing |

## 1. Migrations (M-1, M-2): NOT authorized; hashes current, all older hashes VOID
| Migration | Branch @ commit (verified) | sha256 | Status |
|---|---|---|---|
| Company 0072 rev8 (attachment scan quota) | `feature/3.12-remainder-local` @ `d1108298` | `0c14d6908ae5ef3211a63479cdcc421f58d4a1cda0f903cbe0c0e0a563c3d94c` | independently approved; Q3 open |
| Company 0074 rev5 | `feature/b6-drafts-local` @ `3bf5513e` | `730038594d183887be69fd7d2a216613ec7b50bed8d9ad2555e48dc305479c5b` | independently approved |

0073 (3.21/b6 draft) and 0075 are authorized by bytes but wait. After authorization 0072-0075 integrate as one batch; the remaining protected patch C steps (0072-0075 generator checks) need the owner label. Effort after answer: one integration batch plus full-diff review. Security/accounting: no posting in these drafts per their packages (NOT re-verified here). Fail-closed: not integrated. Re-verify each hash against its branch head before authorizing (heads fetched today match the table). Other migration drafts (L4a system 0049 / company 0076) are design hashes only and need a delta review first (handoff).

## 2. 3.13 S4d-8 recovery (A-1..A-5)
Source: `docs/PHASE-3.13-S4D-8-RECOVERY-DESIGN.md` sections 4, 5, 12-15 (a PROPOSAL; sections 14 and 15).
* A-1 Q4: names `company.commercialaccounting.recover` (re-run) and `...resolve` (class B); catalog-only, granted to no preset, approver may not resolve own document under A. B mixes duties; C needs four-eyes via the approval framework. Pinned by tests and stored role grants once named.
* A-2 Q9: D-348 (2) fixes creator = approver; alternative changes who may approve the draft journal (JournalService separation: NOT VERIFIED in detail). A-3 Q10: A fail closed; B/C let recovery work after a later mapping with a COGS leg but are accounting rules.
* A-4 Q1/Q2: class B documents stay Pending and block period close with no in-product remedy under A (consequence stated in the design). Q1 B is a D-351 policy change; any stored resolution state is a NEW migration needing its own authorization (R5).
* A-5 Q-E (`docs/PHASE-3.13-S4D3-5I-REVENUE-DATE-DESIGN.md` 15.10): until answered, S4d-8 activation of delivery-based, direct-mode and shape-2 types is blocked.
* NOT VERIFIED (design section 15): which column records the inventory accounting version used by a stock posting (without it the re-run cannot judge against the posting-time version and could only refuse); whether audit event registration needs more than a constant. Engineering to verify; not an owner decision.
* Unblocks on answers: R3 (A-1..A-3 plus verification), R4/R5/R7 per the design slice table; production registry stays empty until S4d-8. Fail-closed: no recovery operation exists.

## 3. Purchasing S6 (S-1, S-2, S-3)
Source: `docs/PHASE-3.15-S6-MIGRATION-AUTHORIZATION-PACKAGE.md` (draft `origin/feature/3.15-s6-register-draft`, revision 5, sha256 `ca307d1892c3fdfc6b034ae7e5082fd2749977259822bc707e739c3c61c400fa`; older hashes superseded; accounting review `origin/docs/review-3.15-s6-draft-6` APPROVE for the SQL design; no SQL authorized). Package order: Q-S6-1, Q-S6-2, Q-S6-7, then 3-6.
| ID | Question | Recommendation in source | Fail-closed meanwhile |
|---|---|---|---|
| Q-S6-1 | Uninvoiced returns: (a) sibling return-clearing table later; (b) one register with `kind` now; plus S8-2 policy on which quantity a return takes first | (b), before authorization | S8 wiring disabled |
| Q-S6-2 (S-1) | Expected tax per receipt line: DB enforcement (needs reviewed sealed order-line tax) or application plus journal-equals-register check. Consequence V-18 (`docs/VERIFICATION-BACKLOG.md`): refusal `cleared_tax_exceeds_expected_tax` makes the receipt's expected tax authoritative over supplier tax (example: 10 units, ExpectedTax 0.05, supplier tax 0.01 per one-unit invoice: 6th refused) | none recorded | matcher inert, refuses |
| Q-S6-3 | Confirm tolerance (option B, disabled) later needs a forward-fix of this guard | none recorded | exact residual |
| Q-S6-4 | Account identity enforced in application plus tests, not SQL | none recorded | application only |
| Q-S6-5 | No cancel/re-approval/reversal once register rows exist (as drafted) or release-row design | none recorded | enforced as drafted |
| Q-S6-6 | Foreign currency: base only until 3.18 (D-565 default) | D-565 | refused |
| Q-S6-7 | Separate-mode lines without receipt line (freight, landed cost, services, discounts, withholding): (a) not allowed (equality); (b) allowed with owner-decided posting per kind; (c) separate document | none recorded | lower-bound behaviour pinned |
| Q-NEW-A | Invoice journal date/period must not precede receipt (AR-19, review M-L) | none recorded | inert |
| Q-NEW-B | Cumulative vs per-portion rounding on purchase side: NOT VERIFIED (review L-M) | none recorded | exact match, tolerance off |
| V-17 (S-3) | Units 6 to 9 of the example receipt are stranded by the value and tax caps (invoiceable only as the final residual share); no tracker row yet | add a tracker row naming the implementing slice (reviewer follow-up; lead records it) | fail-closed |
Source for V-17/V-18: `docs/review-records/3.15-S6-matcher-parity-review.md` (`origin/docs/review-s6-matcher-parity`, head `2dbe1559`: approve). Unblocks: S6 SQL authorization, then S8 wiring.

## 4. Other accounting and licensing (Z-1, L-1)
* Z-1 S3E-ZERO-AMOUNT-2026-12-04 (D-422): S3e refuses a receipt line with explicit zero valuation (`receipt_amount_required`); a team reading, not owner-approved. Recommendation in register, not a decision: keep refused for Release 1 (no costing basis) unless the owner defines a zero-cost receipt rule. S3e stays WIP until answered.
* L-1 OWNER-2026-12-11-L4A-LICENSED-OVER-LIMIT (commercial scope; L4a security review M4): a VALID licence with limits below the data already present. Register recommendation (not a decision): A writes refused in companies beyond `maxCompanies` (customer picks which stay active) and writing sign-in limited to licensed named users; all companies readable, reportable, exportable, backupable; perpetual never disabled by time. B current behaviour permanently; C whole install read-only. Implemented meanwhile: no new company/user beyond limits (AT-L4A-R-M4). L4b wiring must not ship before the answer. Licensing activation also remains blocked by the separate signing-key allow-list blocker (CLAUDE.md).

## 5. Security follow-ups and protected-file instructions (X-1, X-2, P-1..P-4)
**X-1 audit 5.2 M-1..M-3** (`docs/SECURITY-5.2-FOLLOWUPS-2026-12-12.md` on `origin/batch/9-local`; H-1 fixed in batch):
| Item | Options | Recommendation in source | Implication |
|---|---|---|---|
| M-1 widening approval does not bind role holder set (TOCTOU) | A hash of assignment set in payload; B refuse if any assignment created after request; C accept | B now (service-only, no migration); A later | widening of a role that gains a holder needs re-filing |
| M-2 reactivating a non-identity-admin user revives privileged assignments without approval | A route through approval; B revoke on disable (destructive); C accept | A | changes who may re-enable |
| M-3 MFA "roles" policy downgrade by role substitution (ordinary roles) | A coverage by permission set; B treat uncovered as downgrade; C record limitation | C now with explicit acceptance, B follow-up | A alters existing MFA coverage |
| L-1..L-3 | L-1 request id on events; L-2 re-check requester at claim; L-3 accept alias limitation | implement L-1; L-2 stricter; record L-3 | L-2 owner-visible |
Fail-closed: behaviour unchanged.

**P-1 SA-04/SA-05** (approved in principle 2026-12-11; `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md`; final diffs need SEPARATE authorization). UPDATE: the diffs are now prepared, NOT applied, on `origin/feature/4.7-5x-local` @ `a2326121`: `docs/protected-diffs/sa04-pin-actions-to-sha.patch` and `sa05-rust-audit-and-dependabot.patch` (the older handoff saying "not prepared" is outdated; correctness and SHA resolution NOT re-verified here). Needs the owner label `ci-change-approved` and a recorded instruction; touches protected workflow files and, for registration of the audit job, `.github/required-checks.json` (only after its first green run), possibly `tools/verify/**`. Risk: a wrong SHA breaks workflows; mitigation: resolve each SHA by API, run every workflow on the PR. Fail-closed: mutable tags, no Rust advisory gate.
**P-2 V-14** (`docs/VERIFICATION-BACKLOG.md`): MigrationGuard L-1 (raw NotNullDrop count equals canonical count) and L-2 (bind Set and Version in allowlist entries); Low, accepted in D-487; protected guard area; NOT BUILT; needs the owner's explicit instruction.
**P-3** `docs/protected-diffs/licensing-tests-ci.patch` + `...-step2-required-check.patch` (on `feature/4.2-integrated`, per handoff, count 73): not applied.
**P-4** Local SDK model (`docs/LOCAL-SDK-QUEUE.md` on `origin/docs/local-sdk-operating-model`): approve edits to `CLAUDE.md`, `docs/SESSION-ROTATION.md`, `docs/CLAUDE-OPERATIONS-REFERENCE.md` and values `local_agent_limit: 2`, `local_workers_enabled: false`, ceiling 4. Not approved: workers stay disabled.
**X-2** 4.1 S5 mark-read needs INSERT on the system read-receipt table (system 0047, merged) for the runtime account (`docs/PHASE-NOTIFICATION-CENTER.md` section 13). Form of the grant is the owner's (authorized migration step or approved grant). Fail-closed: no mark-read, service unregistered; D-575 gate: audience must use verified `UserRow.TrustedEmergency`.

## 6. UI owner choices (U-1..U-5)
Source: `docs/UI-UX-MODERNIZATION-BATCH.md` (A8 line 21, A13 line 27, follow-ups lines 73-76); branch `codex/ui-modernization`. None is decided by agents; implementation continues around them.
* U-1 A8 (BLK-O): navigation width 240 (R3) vs 182 and tool column 320 vs 205 (R3 vs R5). Affects the workspace geometry gates.
* U-2 L1-ACT: only the cash voucher shows document activity in the History tab; five other screens keep it above tabs; choose one placement for all.
* U-3 L3-CLIP-L1: last Information Panel line cut by the approved 28vh cap (RG-4, e.g. journal EN 1366 scrollHeight 374 vs 199); raise/remove the cap or compact the calculator (D-497).
* U-4 CV-REF: no approved standalone cash voucher editor reference exists; supply one or accept production-only evidence.
* U-5 A13: geometry/visual known-gaps pins closed by A2-A4 are removed in a separate final commit in protected `e2e-geometry/known-gaps.json` and `tools/verify/tests/known-gaps.test.js`; the owner applies `ci-change-approved`.

## 7. Technical seam T-1: 3.17 R4 credit-limit warn-only record target
Warn-only is APPROVED (`docs/PHASE-3.17.md` lines 66, 106, 120; D-530 ODP-17 = A): no refusal, "a recorded warning". Verified in code: `CreditLimitOutcome` has only `NotEvaluated = 0` (`src/backend/Hasm.Infrastructure/Sales/CreditLimitSeam.cs` line 11) and `CommercialDocumentService.cs` line 537 throws `credit_limit_outcome_unsupported` for anything else (the evaluation call is at about line 536). MISSING: where the warning is recorded. Options: (a) audit event inside the approval transaction; (b) a field in the approval response; (c) a table (a migration, would need its own owner authorization). A new audit event code may need allocation; whether that touches a migration or a protected file is NOT VERIFIED (existing commercial accounting events 2310-2317 are code constants; whether the catalog has other registration points is NOT VERIFIED). Framing: the lead can decide the technical record target under D-048 if the audit-code allocation needs no migration or protected file; otherwise it comes to the owner. No answer needed now.

## 8. Items needing no owner decision
* X-3: the Cloud PG wrapper accepts a shallow clone (`docs/CLOUD-PG-VALIDATION.md` line 29: a shallow file can only shrink what counts as an ancestor of `origin/main`, never add trust). Acceptance is documented; the owner may confirm or require a full clone.
* N-1 D-584 (PR 766, head `c842c7db`, open; NOT merged so D-584 is not on `main` yet): the 365-day `key-rotation-check` age default is an advisory routine engineering default (finding `rotation_due`, exit 8, range 1..3650, no automatic action). No owner decision unless the owner wants a binding rotation period.
* Batch 8/9 engineering items (D-1, D-2, L-5, L-8, M-A symlink FreeBytes, M-2 on issue 741): see `origin/docs/review-batch8` and `origin/docs/review-batch9-delta`; no owner action.

## NOT VERIFIED in this document
Patch correctness (P-1, P-3), current status of P1-1R, the inventory accounting version column, audit-code registration impact (T-1), the statuses of branches other than the heads quoted, and whether `origin/batch/9-local` content (cited) has since moved (head `9cca62a1` when read).

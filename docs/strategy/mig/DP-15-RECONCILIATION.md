# DP-15 reconciliation with the ACCEPTED-CONDITIONAL resolution of Q-PUR-007 (documentation only, 2026-12-15)

Nothing here authorizes SQL bytes, a migration number, a protected file or an activation. It records one finding and prepares ONE design-only authorization text. Business questions that the register already resolved are not reopened.

## 1. Sources read (all on `feature/batch-1-2-cloud` `2a5f66268`)
- `docs/strategy/batch0/QUESTION-REGISTER.md` entry Q-PUR-007 (lines 851-863) and `ANSWER-REGISTER.md` row Q-PUR-007: Status PROPOSED (history), Reconciled disposition ACCEPTED-CONDITIONAL, owner decision needed Y, class OWNER-AUTHORIZATION, DP-15.
- `docs/strategy/batch0/OWNER-DECISIONS-OUTSTANDING.md` line 84 (DP-15 maps to Q-PUR-007 only) and line 59.
- `docs/strategy/RESIDUAL-QUESTIONS-RESOLUTION.md` lines 51, 225, 426: Q-PUR-007 "conditional (direction accepted, conditions open)"; table D (exact-artifact authorizations remaining): "exact-hash authorization".
- `docs/strategy/batch0/reconciliation/R2-inv-sal-pur-cdf-cash.md` line 60 and line 147: "design approval only; exact SQL needs separate AUTH after generator, delta review and real-cluster run; migration number per Q-ADM-010"; "Q-PUR-007 design-only approval".
- `docs/owner-requests/OWNER-DECISION-PACKAGE-2026-12-14.md` DP-15 (lines 150-155): the design template and the exact-stage template.
- Register rows: `OWNER-2026-12-14-PENDING-CP4A-S6-REV6` (INTEGRATION-STATUS line 477, PENDING), `OWNER-2026-12-14-BATCH0-ACCEPTANCE` (D-633), D-609, D-619, D-637, D-601..D-608 (E-1..E-8), D-528 ODP-01 B.
- The rev6 draft `docs/drafts/company-supplier-invoice-clearing-register-rev6.sql.draft` and reviews `docs/review-records/pkg-purch-review.md` (head 2770a2c8, request changes), `pkg-purch-review-delta.md` (head 1b8e0d14, request changes M-3, L-6), `pkg-purch-review-delta2.md` (head 703d50da, approve).

## 2. What each source says (citations)
1. The owner's Batch 0 acceptance (D-633) accepted the review recommendations as the basis of consolidation. For a CONDITIONAL entry it is "direction only, every condition binding", and it "does NOT authorize exact migration/guard/protected-file bytes".
2. Q-PUR-007 final resolution (D-637, D-048): "the Answer above is the concrete implementation answer; ... The binding conditions of the Reconciled line are NOT cleared: remaining exact-hash authorization is listed in table D of `RESIDUAL-QUESTIONS-RESOLUTION.md`; the implementation gate (table E) is outstanding."
3. The Answer (the accepted direction): "design approval now with the DP-15 template; exact SQL after generator, delta review and a real cluster run (77 cases, 9 mutants, C31..C40)". D-609: "New S6 design revision with its exact SQL SHA-256 to be presented separately; no approval of the old draft hash `ca307d18...00fa` or future SQL."
4. DP-15 itself asks for exactly two replies: a DESIGN reply bound to `861463f4...2abf` ("this is NOT an SQL authorization") and, much later, an exact reply bound to the GENERATED file hash.
5. `OWNER-2026-12-14-PENDING-CP4A-S6-REV6` still reads PENDING/OPEN. The register wins over that older row where they differ (INTEGRATION-STATUS own rule, and the stale-label notice in `OWNER-AUTHORIZATION-PACKAGE.md`), but the row is correct on one point: no owner reply bound to the rev6 hash is recorded anywhere (grep of DECISIONS.md, INTEGRATION-STATUS.md, OWNER-DIRECTIVE-RECORD-2026-12-13.md: the hash `861463f4...` appears only in the request, review and status documents, never in an owner answer).

## 3. Sub-questions: what is answered, what is not
| Item | Status | Citation |
|---|---|---|
| Q-CP4a-2 receipt recognition fact (E-5) | answered: sealed link row, explicit lineage | Q-PUR-002 ACCEPTED-RECOMMENDED |
| Q-CP4a-3 who posts the uninvoiced return; lineage evidence | answered: one event, one transaction, ambiguity refused; rev6 keeps kind 2 refused | Q-PUR-003 ACCEPTED-RECOMMENDED |
| Q-CP4a-4 net debit equality on the declared GRNI account | accepted CONDITIONALLY: declared source components and account identity verified, netting must not hide offsetting errors, independent accounting review | Q-PUR-004; the review records above verified E-3/E-4 as drafted |
| Q-CP4a-5 late landed cost | answered: refused until a reviewed amendment | Q-PUR-005 APPROVED, D-258 |
| Q-CP4a-7 exact derivation | answered: use `ExactReceiptValuationDerivation` | Q-PUR-006 |
| Q-CP4a-1 partial invoice difference; Q-CP4a-6 tax source | concrete FAIL-CLOSED answers (refusal stays); no posting rule invented | Q-PUR-001, Q-PUR-008 under D-637; the draft does not depend on a rule for them |
| Design review of the rev6 text | DONE: approve at `703d50da7c2f671f8f3e4ffd30252d674c0ae69f`, no Critical/High/Medium open, one Low (L-7, wording) | `pkg-purch-review-delta2.md`; draft hash 861463f4953688e5358b5e5db265bd9f2cee72627ddfeeaaab88780e58472abf, 45598 bytes, recomputed 2026-12-15, match |

## 4. Determination: outcome (ii)
DP-15 is (ii): ANSWERED EXCEPT A DESIGN-ONLY AUTHORIZATION STILL REQUIRED, and, separately, the exact-SQL authorization is a later item that cannot yet be requested.

Reasoning:
- Not (i): Q-PUR-007's resolution is explicitly "direction only" with the conditions "NOT cleared" (D-633, D-637). The accepted direction IS the plan "design approval now, exact SQL later", so the answer to the question "what must the owner do" is known; but the design approval itself, bound to a hash, has not been given. Treating the Batch 0 acceptance as a hash-bound design approval would be an implicit extension of an acceptance that expressly excludes bytes, and D-619 forbids blanket authorization.
- Not (iii): the question is not open. Its answer, the sequence, the conditions, the superseded hashes and the independent design review all exist.
- (ii) holds: the only missing owner act for the DESIGN stage is the single reply of section 5. It carries no SQL, no number, no protected file and no activation.

## 5. Remaining design-only authorization text (no SQL bytes authorized)
Prepared for the owner, to be used as written (D-254 form: exact hash, one item, one commit). Any byte change of the draft voids it.

> I approve the S6 revision 6 DESIGN of `docs/drafts/company-supplier-invoice-clearing-register-rev6.sql.draft` (sha256 `861463f4953688e5358b5e5db265bd9f2cee72627ddfeeaaab88780e58472abf`, 45598 bytes, at the commit that carries the independent delta review `docs/review-records/pkg-purch-review-delta2.md`, head `703d50da7c2f671f8f3e4ffd30252d674c0ae69f`) as the basis for the generated migration. This is NOT an SQL authorization: it authorizes no migration bytes, no migration number, no protected file, no trigger switch and no activation. The superseded hashes `ca307d18...00fa`, `11d4569a...18b1` and `2c91b112...d6ba` are never to be authorized.

Scope and effect of that reply (design stage only):
- Allows the generator `tools/schema/company-<NNNN>-supplier-invoice-clearing-register.cjs` (with `--check`) to be written from the logical-name draft, and the S6 persistence code, S12 facts and S7-S10 wiring design to proceed fail-closed (E-7 partial paths stay refused).
- It does not allow the generated file to be merged. A NEW hash of the generated numbered file is presented afterwards.

## 6. What the later exact-SQL authorization still needs (not requestable today; each item stated precisely)
1. A recorded, final company number for the register (see the numbering gap below).
2. The generator and its `--check` line (`backend.yml`, protected: owner instruction and label) and the generated file's hash.
3. A delta independent review bound to the generated bytes and a PostgreSQL cluster run through `scripts/test-pg/cloud-validate.sh` of rev5's 77 cases, 9 mutants and the new cases C31..C40 (C37..C40 exist only as a plan). NOT RUN: no cluster run of rev6 exists anywhere (reviews say "by instruction").
4. C#-versus-SQL parity of the new `kind` and `grni_account_id` columns on a real cluster. NOT RUN.
5. The activation gate recorded by review M-1 (uninvoiced returns refused at SQL until kind 2 is enabled by a forward fix after Q-CP4a-3 wiring) stays tracked as `TR-3.15-CLEARING-SERVICE`; it is an activation gate, not a bytes condition.
6. Q-PUR-004's binding conditions (component and account identity verification; independent accounting review) are met at design level by the reviews above; they are re-confirmed on the generated bytes.
No professional (Syrian accounting or tax) sign-off exists or is claimed (E-2, E-9; Q-PUR-008 stays fail-closed).

## 7. Numbering gap that affects this item (finding, NOT decided here)
The register number is UNSETTLED in the repository: `MIGRATION-NUMBER-ALLOCATION.md` table gives company 0077 (baseline order), its section 3 "Alternative B" and the Cloud-unlock recommendation give 0076, and `INTEGRATION-STATUS.md` MIGRATION-NUMBER-ALLOCATION-DRAFTS fixes 0078..0082 for the other drafts and says nothing about 0076/0077. Under the gap rule 0078..0082 cannot merge before 0076 and 0077 exist, and the only recorded candidates for them are this register and the D-569-blocked Trial counter (company 0076). The lead must record the final 0076/0077 allocation before any hash for 0076..0082 is requested; a renumbering voids hashes. This reconciliation does not choose.

## 8. What could not be determined
- Whether the owner gave, in a session message not committed to the repository, a hash-bound design approval of `861463f4...`: none is recorded in any committed document.
- The final number (section 7).
- Whether the owner wants the design reply before the generator exists (the accepted Answer says "now"; the register does not prescribe the timing otherwise).

# Owner decision package, 2026-12-12 (DRAFT, consolidated; nothing here is decided)

SUPERSEDED by `docs/OWNER-DECISION-PACKAGE-2026-12-13.md` (refreshed answer sheet; several items here are already authorized or answered).

Status: a compilation of open owner items from existing records only. It decides nothing, invents no accounting rule and changes no protected file. "Recommendation" repeats what the cited record recommends; where a record names none the cell says so. Every item stays fail-closed (inert, disabled or unchanged behaviour) until the owner answers. Sources are branch-qualified because several records are not on `main` yet. Trust GitHub over this text.

## 1. Audit 5.2 security follow-ups M-1, M-2, M-3 (access policy; not routine under D-048)
Source: `docs/SECURITY-5.2-FOLLOWUPS-2026-12-12.md` (on `origin/batch/9-local`); confirmation review `docs/review-records/5.2-H1-fix-review-2.md` (`origin/docs/review-5.2-h1-fix-2`): M-1..M-3 correctly left open. H-1 itself is fixed in the batch.

| Item | Decision needed | Recommendation in source | Implications | Fail-closed meanwhile |
|---|---|---|---|---|
| M-1 widening approval does not bind the role holder set (TOCTOU) | A: bind hash of the role's assignment set in the payload; B: refuse execution if any assignment was created after the request was filed; C: accept and document | B now (service-only, no migration, no payload change); A later if holder display is wanted | Legitimate widening of a role that gains a holder during the approval window needs a re-filing | Behaviour unchanged; residual risk as stated in the 5.2 review |
| M-2 reactivating a non-identity-administrator user revives privileged company assignments without approval | A: route reactivation through an approval when the user regains a privileged effective grant (bound to user and company set); B: revoke assignments on disable (data-destructive, breaks reversible disable); C: accept | A (same family as D-574 membership revival) | Changes who may re-enable a user | Unchanged; only identity-administrator reactivation is routed |
| M-3 MFA "roles" policy downgrade by role substitution (ordinary roles only; privileged roles stay MFA-mandatory, D-096) | A: coverage by permission set; B: treat a change that leaves a covered user uncovered as a downgrade (approval); C: record the limitation | C now with explicit owner acceptance, B as follow-up slice; A is most robust but changes MFA semantics for existing companies | A alters existing companies' MFA coverage | Unchanged |
| L-1, L-2, L-3 (same document) | L-1 add request id to company-stream access events; L-2 re-check requester at claim; L-3 accept alias-account limitation | L-1 implement (routine); L-2 re-check (stricter: an approved request of a since-demoted requester stops executing); L-3 record and accept | L-2 is owner-visible | Unchanged |

## 2. Protected CI change request SA-04 and SA-05 (never prepared as diffs yet)
Sources: `docs/OWNER-DECISIONS-FINAL-2026-12-10.md` (consolidated protected-change request text), `docs/OWNER-DECISIONS-2026-12-11-CONSOLIDATED.md` (approved in principle; final diffs need SEPARATE authorization), `docs/SECURITY-AUDIT-5.2-PREP-2026-12-11.md` (all on `origin/batch/9-local`). `docs/RESTART-HANDOFF.md`: diffs NOT yet prepared.

| Decision needed | Recommendation | Implications | Fail-closed meanwhile |
|---|---|---|---|
| Authorize ONE protected PR (label `ci-change-approved`, recorded owner instruction) once the exact diffs are prepared: (1) pin every `uses:` (actions/*@v4, dtolnay/rust-toolchain@stable/@master, third-party tags) to a 40-character SHA with tag comment; (2) new `.github/dependabot.yml` (github-actions weekly); (3) required pinned `cargo audit` (or `cargo deny advisories`) job on `src/desktop/src-tauri/Cargo.lock`, registered in `.github/required-checks.json` only after its first green run; `tools/verify/**` only if its tests pin workflow text | Direction already approved in principle (owner 2026-12-11) | A wrong SHA breaks every workflow (mitigated by resolving each SHA through the API and running every workflow on the PR); touches `verification.yml`, `required-checks.json`, possibly `tools/verify/**`, all protected | Workflows keep mutable tags; no Rust advisory gate in CI (lock manually patched in `d1a8d489`) |

## 3. Purchasing S6 clearing register (company migration draft, NOT authorized)
Source: `docs/PHASE-3.15-S6-MIGRATION-AUTHORIZATION-PACKAGE.md` and draft SQL `docs/drafts/company-supplier-invoice-clearing-register.sql.draft` on `origin/feature/3.15-s6-register-draft` (revision 5, sha256 `ca307d1892c3fdfc6b034ae7e5082fd2749977259822bc707e739c3c61c400fa`; revisions 2 to 4 hashes are SUPERSEDED). Accounting review 6: `origin/docs/review-3.15-s6-draft-6` (APPROVE for the SQL design; M-K/M-L block wiring, not the text; no SQL is authorized by it). The package's own answer order: Q-S6-1, Q-S6-2, Q-S6-7, then Q-S6-3 to 6.

| ID | Decision needed | Recommendation in source | Implications | Fail-closed meanwhile |
|---|---|---|---|---|
| Q-S6-1 | Uninvoiced returns: the matcher and GRNI register let returned quantity consume the same rounding series as invoices, but the draft persists invoice clearings only (DB caps weaker than matcher). (a) sibling append-only return-clearing table in a later migration with a forward-fix of the guard; (b) one register with a `kind` column now. Also needs the S8-2 policy: which quantity a return takes first when a line is partly invoiced | (b), decided before authorization, otherwise S8 wiring stays disabled | The SQL changes if (b) is accepted; S12 tests add return/invoice mixed-series cases | S8 wiring disabled; register inert |
| Q-S6-2 | Source and re-derivation of expected tax per receipt line: database enforcement (needs sealed order-line tax in reviewed form) or application plus journal-equals-register check | None recorded (code proposes: from the sealed order line, proportional, same rounding as value) | SQL does not re-derive `tax_debit`. See the consequence in section 4 | Application enforces; wiring not done |
| Q-S6-3 | Final-residual rule with tolerance (exact while option B tolerance is disabled): confirm that activating tolerance later needs a forward-fix of this guard | None recorded (package asks to confirm the route) | Tolerance needs separate authorization, settings and a rounding-difference account | Tolerance disabled; exact residual |
| Q-S6-4 | Account identity in the database: SQL checks base debits and credits are each at least the register total (lower bound), not which accounts. Is application-level enforcement plus S12 tests acceptable | None recorded | Enforcing accounts in SQL would couple the register to the mapping version and supplier role | Application-level only |
| Q-S6-5 | Invoice reversal: draft ENFORCES no cancel, no re-approval, no reversal of the register's journal once rows exist; owner may instead decide a release-row design (its own migration) | None recorded (draft encodes the proposal) | Cleared quantity is never released | Enforced as drafted |
| Q-S6-6 | Foreign currency: base currency only until 3.18 (D-565 default); confirm | Default D-565 | Tracker row TR-3.15-FX-GRNI stays open | FX refused (`fx_difference_not_supported`) |
| Q-S6-7 | Separate-mode invoice lines not tied to a receipt line (freight, landed cost, services, discounts, withholding, second payable line): (a) not allowed, check becomes equality per side; (b) allowed with a defined owner-decided posting per kind; (c) allowed only as a separate document | None recorded | Decides whether the journal check is a lower bound or an equality; (b) needs accounts and line kinds from the owner | Draft keeps the lower-bound behaviour pinned by a test |
| Q-NEW-A | Period or date cutoff: nothing checks that the invoice journal date/period is not before the receipt (draft requires only an approved receipt); could debit GRNI plus payable before receipt (AR-19). Owner rule needed (review finding M-L) | None recorded | Blocks wiring/activation, not the SQL text | Matcher inert, no caller |
| Q-NEW-B | Cumulative versus per-portion rounding (P1-3/OR-2) on the purchase side: NOT VERIFIED (review L-M); owner to confirm which applies | None recorded | Affects parity of residual/cap arithmetic | Exact-match valuation retained; tolerance disabled |
| Hashes | Authorization of the exact SQL would reference the revision 5 hash above | n/a | Any later revision voids the hash | Migration unauthorized, not run |

## 4. Consequence of the S6 matcher parity fixes (new, owner-visible)
Source: `docs/review-records/3.15-S6-matcher-parity-review.md`, delta section (`origin/docs/review-s6-matcher-parity`; head `2dbe1559`; approve; Critical/High/Medium 0 open). Code on `origin/feature/3.15-s6-matcher-parity-local`, inert, no caller.

| Decision needed | Recommendation | Implications | Fail-closed meanwhile |
|---|---|---|---|
| Accounting flag Q-1 (not decided by the reviewer; part of Q-S6-2): the new refusal `cleared_tax_exceeds_expected_tax` makes the receipt's ExpectedTax and its per-share rounding authoritative over the supplier's invoice tax. Example: receipt 10 units, valuation 1.00, ExpectedTax 0.05; a supplier charging 0.01 tax on each one-unit invoice (net 0.10) has invoices 1 to 5 accepted, the sixth refused, and only an invoice for the remaining units showing tax 0 clears | None recorded; must be settled before wiring | Nothing is written off and tax cleared never exceeds expected tax; but real supplier tax can be refused | Refusal is fail-closed; matcher inert |
| Tracker L-2 (Low, OPEN): GRNI units can be stranded by the caps (value cap and now the tax cap: units 6 to 9 in the example can be invoiced only together as the final residual share). No tracker row exists yet | Add a tracker row naming the implementing slice (the reviewer's follow-up; the lead records it) | Operational: stranded receipt quantity until wiring defines the handling | Fail-closed |
| L-3 (Low, OPEN): no test pins rounding of the tax cap (mutant D3 survives) | Add a sub-minor ExpectedTax case (e.g. 0.056 with 2 minor units); engineering item, no owner action | None | n/a |

## 5. 4.1 S5 security-notice mark-read GRANT
Source: `docs/PHASE-NOTIFICATION-CENTER.md` section 13 (main, line 130); `docs/PHASE-4.1.md`; Batch 8 review `docs/review-records/batch8-full-diff-review.md` (`origin/docs/review-batch8`).

| Decision needed | Recommendation | Implications | Fail-closed meanwhile |
|---|---|---|---|
| Mark-read needs INSERT on the system read-receipt table (system 0047, on main). The runtime account holds only READ privileges until 4.1 S5. Decision: whether and how the runtime account receives that INSERT (privilege change; the form of authorization, for example inside an authorized migration or an owner-approved grant step, is for the owner) | None recorded in the sources | NC-S4 adapter and mark-read stay blocked until granted; D-575 wiring gate: audience must use verified `UserRow.TrustedEmergency` (review M-1, recorded as code comment gate, not wired) | Service has no mark-read and is not registered; no one can mark notices read |

## 6. Migrations 0072 and 0074 (NOT authorized; hashes current, all older hashes VOID)
Source: `docs/RESTART-HANDOFF.md` and `docs/PROGRESS-REPORT-2026-12-11.md` on `origin/batch/9-local`.

| Migration | Branch @ commit | sha256 | Status and open question | Fail-closed meanwhile |
|---|---|---|---|---|
| Company 0072 rev8 (attachment scan quota) | `feature/3.12-remainder-local` @ `d1108298` | `0c14d6908ae5ef3211a63479cdcc421f58d4a1cda0f903cbe0c0e0a563c3d94c` | Independently approved; owner question Q3: with the scanner OFF, serve legacy files unscanned as built, or refuse | Not integrated |
| Company 0074 rev5 | `feature/b6-drafts-local` @ `3bf5513e` | `730038594d183887be69fd7d2a216613ec7b50bed8d9ad2555e48dc305479c5b` | Independently approved | Not integrated |

Implications: 0073 and 0075 are authorized but cannot integrate until 0072/0074 are authorized (the loader refuses gaps). After authorization, 0072 to 0075 integrate as one batch; the protected patch C remaining steps and the 0072-0075 steps need the owner label. Recommendation: none recorded beyond the authorization request itself; the hashes above are the exact content to authorize or refuse. Re-verify each hash against its branch head before authorizing.

## 7. Batch 8 follow-ups (receivables and cheque endpoint ordering)
Source: `origin/docs/review-batch8` record (`origin/batch/8-local`; delta confirmation at `c79dc176`: approve, no Critical/High/Medium open). These are engineering items, listed so the owner sees what stays inert.

| Item | Recommendation in source | Implications | Fail-closed meanwhile |
|---|---|---|---|
| D-2 (Low): `ReceivablesReadEndpoints` (Items, Ageing) parse and return 400 on parameters before the service permission check, so an unauthorized caller can tell 400 from 403 (no data leak) | Apply the CanView-first guard before activation | Needed before any receivable document type is registered | Surface inert (`NoReceivableDocumentTypes`) |
| D-1 (Low): the cheque endpoint 403-before-400 order has no endpoint-level test | Add with the next endpoint change | None | Service refuses already |
| L-5 (receivables loads all open items then filters/pages in memory; a broken hidden-branch row yields 409 `invariant_violation`) and L-8 (M-K/M-L as wiring gates in PHASE tracker rows) | Record as activation gates | Performance and minor leak at activation | Inert |
| Batch 9 note: delta review (`origin/docs/review-batch9-delta`, head `563cc696`) is `request changes` for M-A (symlink-resolved FreeBytes path); M-2 (Codex frontend reservation) is a coordination item on issue 741 | Engineering fixes, no owner decision | Batch 9 PR waits on them | No PR opened |

## 8. Local SDK operating model: proposed protected-file text (none applied)
Source: `docs/LOCAL-SDK-QUEUE.md` sections 6, 8, 9 on `origin/docs/local-sdk-operating-model`. PROPOSAL; binding only after the owner approves the protected text. All three target files are on the never-self-merged list, so the PR needs the owner's explicit merge instruction. No effect on CI gates, tests, migrations or runtime.

| File | Proposed change (verbatim intent from section 9) |
|---|---|
| `CLAUDE.md` | New section "Cloud lead and optional Local SDK worker (owner 2026-12-12)": (a) Claude Cloud is the sole canonical lead-lock owner while active; (b) the Local SDK is an optional subordinate worker acting only through `docs/LOCAL-SDK-QUEUE.md` tasks, with no merge authority, no protected-file, accounting-decision, SQL-activation or coordination-document authority and no re-delegation; (c) its concurrency is `local_agent_limit` (initial 2, ceiling 4 by owner approval) and is outside the five-agent Cloud limit; (d) Cloud never waits for it; (e) every earlier sentence that makes a local lead a lead (hand-over to a "local lead") is superseded |
| `docs/SESSION-ROTATION.md` | One paragraph: the lock is Cloud-only; workers register only through the queue; a local session must never run acquire/ready |
| `docs/CLAUDE-OPERATIONS-REFERENCE.md` | Pointer to the queue document and the claim/reclaim comment formats |

| Decision needed | Recommendation | Implications | Fail-closed meanwhile |
|---|---|---|---|
| Approve (or refuse) the three protected-file edits and the policy values `local_agent_limit: 2`, `local_workers_enabled: false` (flag flipped only by Cloud after approval), ceiling 4 only with owner approval plus recorded resource validation | None recorded beyond the proposal | Queue stays a proposal and workers stay disabled if not approved | `local_workers_enabled: false`; no task may be started |

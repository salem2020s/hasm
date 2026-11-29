# Restart handoff (lead), 2026-11-28: FINAL handoff of the old lead session

Status document for resuming autonomous work in a NEW session. It records state only; it changes no approved decision. Owner decisions are recorded once, verbatim, in docs/DECISIONS.md and in the owner-decision register of docs/INTEGRATION-STATUS.md; this document only points to them.

**The old lead session (2026-11-23 to 2026-11-28) is retired by the owner's instruction of 2026-11-28. It starts no further work. A newer session takes over all HASM development from this document and from GitHub.**

**Model change 2026-11-23 (unchanged): critical security reviews (identity, replay authorization, audit recovery) are deferred and their PRs stay Draft until a suitable independent reviewer is available.**

## How to resume safely (new session)
1. `git fetch origin`; read `git log --first-parent origin/main` and the open pull requests (REST). Trust GitHub over this text where they differ.
2. Re-read the hosted push runs on main for the latest merge commit (Backend with postgres-integration, Frontend, Desktop, Verification). At the time of writing the Backend push run for 31bad51 had NOT been read: main is NOT VERIFIED green on 31bad51 by this document (the same content was green as the pull request head bce3385, see below).
3. Take the next task from "Next slices" below. One migration-carrying pull request at a time (the registry title of backend.yml and the migration numbers are serial).
4. Do not activate anything listed under "Activation restrictions". Do not self-merge the two Draft security pull requests (238, 234) without the required independent security review.
5. Every pull request: independent full-diff review recorded under docs/review-records (validated with main's tools/verify/check-review-record.js), exact-head green hosted checks, merge with the head SHA.

## State of main (2026-11-28; read with `git fetch origin`, `git log --first-parent origin/main` and the files on main)
- main = 31bad51 (31bad516ac9e0ea52c3fae76e76959d4ca07f60e), the merge of PR 247; second parent bce3385 (bce33850a835ce03ed4093288cc636950b4609ac).
- PostgreSQL registry on main: 1863 (title of the step "Verify all 1863 PostgreSQL tests executed and passed" in .github/workflows/backend.yml; the per-class sum was recomputed by the PR 247 reviewer on f1de4b0: 290 classes, sum 1863; NOT recomputed again for this document).
- Migrations on main (read from the two migration directories): system 0001-0041 (0041 = the preset Commercial Document Closer), company 0001-0040 (0039 = the short close, 0040 = the cash vouchers of Phase 3.14 S2a). Next free: system 0042, company 0041.
- Merged since the third refresh (9f5079d), in merge order:
  - PR 246, merge f426792 (head c611c4e): the third refresh of the state documents, documentation only. Record PR-246-state-after-244-review (cc6905e, approve, three Lows).
  - PR 247, merge 31bad51 (2026-11-28, head bce3385): Phase 3.14 slice S2a, cash vouchers WITHOUT posting; company migration 0040; no system migration; registry 1832 to 1863. Details in the next section.
- Hosted push runs on main: for 9f5079d (the merge of PR 244) Backend, Frontend, Desktop, Verification and the Picomatch validation were read as success on 2026-11-24. For 31bad51: NOT read (see "How to resume", step 2).

## PR 247, final status (merged)
- Content: `CashVoucher`, `CashVoucherLine`, `CashVoucherEvent` (company 0040, generator tools/schema/company-0040-cash-vouchers.cjs); kinds receipt and payment; states draft, submitted, cancelled with a reason; PostgreSQL refuses every other transition (approve, reject and submitted to draft included); service and API /api/v1/company/cash-vouchers (list, create, get, update, submit, cancel); branch-scoped codes company.cashvouchers.*; the cash-account guard refuses any transaction isolation level other than READ COMMITTED. Described in docs/PHASE-3.14.md, section 5a.
- NO financial effect: no journal entry, no official number, no ledger or balance row (owner decision D-214 keeps financial posting for cash and bank CLOSED). Fail-closed: nobody can obtain the company.cashvouchers.* codes today (no preset; Company Administrator cannot grant them), so vouchers are unusable in every company until a preset or grant path is approved.
- NOT built: approve, reject, official number, journal, reversal, fiscal-period check, cost-centre allocation, presets, screens; withdraw (submitted to draft) is not in the approved plan and was removed (audit code 2113 and event kind 4 stay unused).
- Review evidence: PR-247-cash-vouchers-s2a-review (bound to e9f441c, request changes: M1 the account guard held only at READ COMMITTED, reproduced; M2 withdraw not in the plan; L1 to L4) and PR-247-cash-vouchers-s2a-delta-confirmation (bound to f1de4b0, approve; interleavings re-run: 0 accepted above READ COMMITTED as owner and as the real runtime role). The merged head bce3385 is f1de4b0 plus one commit that adds only the confirmation record.
- Hosted checks on the merged head bce3385 (REST, read 2026-11-28 before the merge): backend-build-test, postgres-integration, ci-guard, secret-scan, dependency-scan, docs-traceability and guard-selftest all success.
- History worth knowing: one commit (76ec3c9) came from a second owner session ("HASM Release 1 continuation": the submit route binds no body, so it cannot answer 413); it is preserved. The earlier hosted postgres-integration failures were five failing tests (two endpoint-count pins after the withdraw removal, the dump/restore catalog test N18 for the event CHECK, two new tests), not a stale registry; the catalog allowlist was not grown.
- Open Low: L5 (information), the 16 KiB limit declared on the submit route is never enforced because the route binds no body.

## PR lifecycle record (authoritative; REST 2026-11-28 22:30Z; refresh at milestones and before handoffs, no docs-only PR per small change)
Rules: docs/AUTONOMOUS-POLICY.md section 7. Owner of every row: Lead unless a subagent is named. CI is exact-head only; "n/r" = not read.
| PR | Purpose | Head | State / review | CI (exact head) | Migrations / deps | Blocker and next action | Safe to continue |
|---|---|---|---|---|---|---|---|
| 250 | Phase 3.14 S3a cash transfers without posting (new 2026-11-28) | 79777c9 (moving; implementation agent working) | Draft; no review yet | n/r (first checkpoint) | company 0041; registry 1863 + own classes | Agent finishes + pushes; then CI read, independent full-diff review (separate agent, record), fix findings, merge. First in the merge queue. | yes |
| 249 | Policy and lifecycle documentation (this record) | 503b9a1 + lifecycle commit | Draft; no review yet | n/r | none | Independent review rides with the PR 250 review slot; merge after its record; docs-only. | yes |
| 234 | Audit-head link guard, option (a) (security) | c773a7c (REST base ea07aca, `dirty`, 5 days without progress) | Draft; never reviewed | stale (pre-main) | provisional system 0036 / company 0037 -> final: system 0042, company next free after 250 | BLOCKED by the deferred independent security review (model change 2026-11-23). Kept Draft, code preserved. Plan: when a reviewer exists, merge main ONCE, renumber ONCE (after PR 250 merges), review, merge FIRST of the two security PRs (D-261..D-263 recovery builds on it). No merge-from-main before that. | prep only |
| 238 | T2 slice A3 commit-time grant checks and epoch comparison (security) | 2ee2ae0 (REST base 78bb2e8, `dirty`, 5 days without progress) | Draft; H1 fix approved in notes only (no record, NOT VERIFIED) | stale (pre-main) | provisional company 0039 (TAKEN) -> next free after 250 and 234; registry per-class sum | BLOCKED by the deferred independent security review and a record bound to the final head. Kept Draft, code preserved. Plan: renumber ONCE after PR 234 is placed; merge SECOND. Inert (activation closed). | prep only |

Aging (policy thresholds 24/48/72 h): 234 and 238 passed 72 h; lifecycle review done 2026-11-28: complete when the reviewer exists, not closed (unique, valuable work), not renumbered now (it would be redone after PR 250 takes company 0041). Re-review only when the blocker changes.

## Activation restrictions (all CLOSED; none may be opened without the stated condition)
- Financial posting for cash and bank (D-214): closed until an independent accounting review and an independent security review. Slice S2b (approval, numbering, journal) must be built behind this gate.
- Short close (D-201, PR 244): inert in production; no production document type is registered as closable until the owner answers SHORT-CLOSE-READINGS.
- Replay execution (3.8D; D-190, D-191), revaluation execution, the method-conversion guard change (D-193, D-199): closed as recorded in docs/INTEGRATION-STATUS.md.
- Automatic backup deletion (4.3-ACT, D-227) and live restore cutover (CUTOVER-ACT, D-229): closed; activation only on the owner's instruction.
- Audit-head recovery (D-261 to D-263): production activation disabled until a named administrator, fresh MFA and second-person approval exist.
- Production deployment, release and paid services: closed (CLAUDE.md; D-239).

## Unresolved owner decisions
- SHORT-CLOSE-READINGS (register of docs/INTEGRATION-STATUS.md; OPEN since 2026-11-24; not blocking): Q1 the API can close named quantities, not only the whole remainder (recommendation in the register: restrict to the whole remainder unless partial closes are wanted); Q2 no rule separates the closer from the document's submitter or approver, while D-254 asks for segregation of duties (recommendation: the closer must differ from both); Q3 information.
- Withdraw for cash vouchers (submitted to draft): not built and not in the plan; raise it only if the owner wants it (no register item).
- Older open items are unchanged and listed in the register: RESERVATIONS-SCOPE, MIGRATION-ACCOUNT-PRIVILEGES, the owner questions of PR 188, REL-ACC (D-088), and the others named there.

## Known follow-ups recorded by reviewers (not yet done)
- PR 247: L5 (see above). PR 246: L1 (the base of PR 234 is given as the REST base, its fork point on main is cbaff77), L2 and L3 (snapshots superseded; addressed by this document).
- PR 241: L1 (`DatabaseDropAutovacuumTests` still depends on when the autovacuum launcher visits the database, 4-minute bound; a short `autovacuum_naptime` in the hosted service container would make it deterministic). L4 is accepted as recorded; L2 was fixed in the PR; L3 and L5 were done in PR 243.
- PR 243: L3 (for a primary root that is a file-system root, `RetentionInventory.Scan`, `ReplicaTombstones.PrimaryHashes` and `ReadInputsAsync` still receive the bare `RealPath` form; pre-existing, same reads as before).
- PR 244 (also recorded in docs/PHASE-3.13.md): second review L2 (a deadlock victim gets 409 `concurrent_change`, no retry in the service; no change requested); first review L2 (one idempotency key per creator is unique per line only), L4 (`document_short_closed` unreachable while D-075 stands: a test when D-075 changes) and L5 (three sums per line under the line locks: one grouped query).
- PR 245: L1 (focus happens before the selection is committed, so `aria-selected` is corrected by the render of the same key event; effect with a real screen reader not measured), L2 (controlled use with a vetoing owner: focus rests on an unselected tab), L3 (the hand-written tab strip of CompanyDetails.tsx still focuses inside `requestAnimationFrame`: see Next slices), L4 (two of the new tests are coupled to "Tabs schedules no frame"; informational).
- PR 242: its four Lows are addressed by this refresh (Low 1: the conflict state of the open rows is stated; Low 2: the two-state row of PR 241 is gone with the merge; Low 3: the class count behind the registry is given; Low 4: each state line names its source).
- Older: PR 232 L3 and L4 done in PR 243. PR 240 Lows: register consequence cells author-written and the ambiguous "section 13" reference stay open; docs/AUTONOMOUS-STATE.json and docs/AUTONOMOUS-PROGRESS.md are refreshed here for PRs 241 to 245 only (the pull requests merged between #48 and PR 240 are still not itemised there). PR 239 follow-up (list only referenced names in the generator scans). PR 237 L3 done in PR 239.

Session note: the old lead session used at most two short-lived agents at a time; the same limit is recommended for usage conservation.

## Next slices (each short, reviewed, inert where stated)
- DONE: Phase 3.13 short close (PR 244, merged; inert in production until the owner answers SHORT-CLOSE-READINGS).
- DONE (first cut): Phase 3.14 S2a cash vouchers without posting (PR 247, merged).
- NEXT RECOMMENDED TASK: Phase 3.14 slice S3a, cash transfers WITHOUT posting, built exactly like S2a (docs/PHASE-3.14.md section 5: `CashTransfer`, same rules, same-branch and same-currency checks; draft, submit, cancel only; company migration 0041; no journal, number or balance effect; guards refuse isolation levels other than READ COMMITTED from the start; no withdraw). It needs no owner decision and no security-critical review. Alternative of the same kind: the CompanyDetails tab strip (next line). S2b and S3b (approval, numbering, journal) wait for the D-214 gate and need the independent accounting and security reviews before any posting is enabled.
- Small follow-up: the CompanyDetails tab strip focus race (PR 245 L3): focus synchronously, or migrate the screen to the shared `Tabs`.
- Identity integrity: S-2c part 2 (identity-tag bound to the reviewed report hash with per-record dispositions; owner-only audited recovery of rows with invalid tags), S-2b (MFA attempt log), S-1b (logout record), S-3 (access-row tags).
- T2 replay authorization: A3 (PR 238, open, see above), A4 (journal equality), A5 (tooling, read side). Activation stays closed.
- Executor: E2a (requirements T3/T4; correct the opcode name stsflda to ldsflda), E2b, E2c, E3.
- Backup: S8d-2; S8d-3 blocked on S4 and D-099. Audit-head recovery (option b) per D-261..D-263; production activation disabled until named administrator, fresh MFA and second-person approval exist.

## Owner decisions of 2026-11-23 (recorded once; not repeated here)
- D-261, D-262, D-263: audit-head recovery D1, D2, D3 (register item AUDIT-HEAD-RECOVERY-D1-D3; docs/AUDIT-HEAD-INTEGRITY-PLAN.md). The single-operator break-glass is for development and testing only; production activation stays disabled until named administrator, fresh MFA and second-person approval exist.
- D-264: off-machine backup protection, strict default kept (OFFMACHINE-ATTESTATION; docs/PHASE-4.3-S8D-PLAN.md).
- D-265: container/VM confirmation, strict default kept (CONTAINER-VM-CONFIRMATION; same document).
- D-266: identity tagging, conservative default kept (IDENTITY-TAGGING-DISPOSITION; docs/IDENTITY-INTEGRITY-PLAN.md; applies OD-3, D-242).
- D-267 (TEAM decision under D-048, not owner text; PR 244): implementation readings of D-201 for the short close (register item SHORT-CLOSE-READINGS: OPEN with the owner since 2026-11-24, one consolidated item with Q1 partial close, Q2 segregation of duties and Q3 information; not blocking; no production document type is registered as closable until the owner answers). Migration allocation of PR 244: company 0039 = short close, system 0041 = Commercial Document Closer; PR 238 and PR 234 renumber to the next free numbers when they resume.
- D-268 (TEAM decision under D-048, not owner text; PR 247, on `main`): implementation choices of Phase 3.14 slice S2a, cash vouchers without posting (per-voucher event table, update privileged, no preset and nobody can obtain the codes yet, body rules, no financial-history probe, counter-account re-check at approval in S2b, "open" = not cancelled, withdraw NOT built). Migration allocation: company 0040 = cash vouchers S2a (PR 247, merged); next free company 0041, system 0042.
- Next free decision ID: D-269.

Lead defaults applied under existing owner decisions (not owner text; unchanged by this record): S8d Q4 recovery-test window 35 days, configurable downwards only; Q5 existing notification means suffice while the gate is closed, the external channel of T2 D2 is an activation condition.

## Merge gate and working rules
- Merge only through the gate: exact-head green CI read by REST, every review record valid for its bound SHA (main's tools/verify/check-review-record.js), REST mergeable, merge with the head SHA. verify-head.js cannot run here because GitHub GraphQL is blocked; checks are read by REST.
- One PR merges at a time; the PostgreSQL registry title in backend.yml conflicts otherwise. A conflicted merge needs a reviewer's merge-only confirmation.
- Never self-merge protected files (CLAUDE.md, .github/required-checks.json, .github/secret-scan-allow.json, .github/CODEOWNERS, .github/workflows/verification.yml, tools/verify/**).
- Usage conservation: lead plus at most two active agents.

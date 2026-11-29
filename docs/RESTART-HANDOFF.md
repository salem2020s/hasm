# Restart handoff (lead), refreshed 2026-11-29 after PR 253 (main c38fdf0); written 2026-11-28 as the FINAL handoff of the old lead session

Status document for resuming autonomous work in a NEW session. It records state only; it changes no approved decision. Owner decisions are recorded once, verbatim, in docs/DECISIONS.md and in the owner-decision register of docs/INTEGRATION-STATUS.md; this document only points to them.

**The old lead session (2026-11-23 to 2026-11-28) is retired by the owner's instruction of 2026-11-28. It starts no further work. A newer session takes over all HASM development from this document and from GitHub.**

**Model change 2026-11-23: critical security reviews were deferred until a suitable independent reviewer was available. PR 234 has since had its Opus security review (record on main) and is merged; PR 238 still waits for the same kind of review.**

## How to resume safely (new session)
1. `git fetch origin`; read `git log --first-parent origin/main` and the open pull requests (REST). Trust GitHub over this text where they differ.
2. Re-read the hosted push runs on main for the latest merge commit (Backend with postgres-integration, Frontend, Desktop, Verification). For c38fdf0 only Verification was read as success; Backend, Frontend and Desktop were NOT read to completion (see "State of main"), so main is NOT VERIFIED green on c38fdf0 by this document.
3. Take the next task from "Next slices" below. One migration-carrying pull request at a time (the registry title of backend.yml and the migration numbers are serial).
4. Do not activate anything listed under "Activation restrictions". Do not self-merge the Draft security pull request 238 without the required independent security review (Opus recommended; PR 234 is merged).
5. Every pull request: independent full-diff review recorded under docs/review-records (validated with main's tools/verify/check-review-record.js), exact-head green hosted checks, merge with the head SHA.

## State of main (2026-11-29; read with `git fetch origin`, `git log --first-parent origin/main`, REST and the files on main)
- main = c38fdf0 (c38fdf0e2977ce3b6504bbea1f3e2b0143470509), the merge of PR 253 (2026-11-29T05:54:27Z); second parent 2078b7f. Handoff base of the previous version of this file: 4b42137 (PR 248).
- PostgreSQL registry on main: 1896 (title of the step "Verify all 1896 PostgreSQL tests executed and passed" in .github/workflows/backend.yml, read at c38fdf0; per-merge titles: 1863 at 31bad51, 1888 at fab00a8 and after, 1896 at 5b7b58c; the per-class sum was NOT recomputed for this refresh).
- Migrations on main (read from the two migration directories, 84 files): system 0001-0042 (0041 = the preset Commercial Document Closer, 0042 = the audit-head link guard), company 0001-0042 (0039 short close, 0040 cash vouchers, 0041 cash transfers, 0042 the audit-head link guard). Next free: system 0043, company 0043. PR 238 is being renumbered to company 0043 by its agent (so company 0044 is free after it); migrations stay serial, one migration-carrying PR at a time.
- Merged since the handoff base 4b42137 (merge SHA, head merged, record in docs/review-records; all verdicts read from the record files):
  - PR 248, 4b42137 (head 41c9a5b): final handoff of the old lead session; record PR-248-final-handoff-review.
  - PR 250, fab00a8 (head c4a5674): Phase 3.14 S3a cash transfers WITHOUT posting, company 0041, D-269, registry 1863 to 1888; record PR-250-cash-transfers-s3a-review (bound to 79777c9, approve; Lows L1-L3).
  - PR 251, 393f31a (head bfb7ce3): Company Details on the shared Tabs (PR 245 L3); record PR-251-company-details-tabs-focus-review (bound to 9fb0715, approve; three Lows).
  - PR 249, 3a4b63a (head 7b096b5): continuous autonomous development policy and PR lifecycle (docs/AUTONOMOUS-POLICY.md); record PR-249-autonomy-policy-review (bound to 14d95e5, approve; Lows, see below).
  - PR 252, 86c7316 (head 38f4d78): Phase 3.14 S4a shared Web/Tauri screens for cash vouchers and transfers; record PR-252-cash-screens-s4a-review (bound to 15e4308, approve; four Lows).
  - PR 234, 5b7b58c (head 8e77848): audit-head link guard, option (a), system 0042 and company 0042, registry 1888 to 1896; record PR-234-audit-head-link-security-review (Opus security review, bound to b9f6409, approve; Lows L1-L3).
  - PR 253, c38fdf0 (head 2078b7f): Phase 3.15 Purchasing plan, docs/PHASE-3.15.md, docs only; records PR-253-phase-3-15-plan-review (bound to 5bbe92d, request changes: 3 Medium, 5 Low) and PR-253-phase-3-15-plan-delta-confirmation (bound to 9b210d8, approve; all fixed, 4 new Lows).
  - (PR 247, 31bad51, was merged before the base; see the next section.)
- Hosted push runs on main, read by REST on 2026-11-29 shortly after the merges (workflow runs, event push, branch main): c38fdf0: Verification SUCCESS; Backend, Frontend, Desktop and Picomatch validation were pending or in progress and NOT READ to completion; the self-hosted and Linux duplicates were skipped. 5b7b58c: Verification and Frontend SUCCESS; Backend, Desktop and Picomatch were not completed at the read (NOT READ). Earlier merge commits (31bad51 to 86c7316): push runs NOT READ for this refresh; each of those heads had its hosted checks read at its merge gate (records above). main is therefore NOT VERIFIED green by this document beyond the two Verification runs and one Frontend run named.

## PR 247, final status (merged)
- Content: `CashVoucher`, `CashVoucherLine`, `CashVoucherEvent` (company 0040, generator tools/schema/company-0040-cash-vouchers.cjs); kinds receipt and payment; states draft, submitted, cancelled with a reason; PostgreSQL refuses every other transition (approve, reject and submitted to draft included); service and API /api/v1/company/cash-vouchers (list, create, get, update, submit, cancel); branch-scoped codes company.cashvouchers.*; the cash-account guard refuses any transaction isolation level other than READ COMMITTED. Described in docs/PHASE-3.14.md, section 5a.
- NO financial effect: no journal entry, no official number, no ledger or balance row (owner decision D-214 keeps financial posting for cash and bank CLOSED). Fail-closed: nobody can obtain the company.cashvouchers.* codes today (no preset; Company Administrator cannot grant them), so vouchers are unusable in every company until a preset or grant path is approved.
- NOT built: approve, reject, official number, journal, reversal, fiscal-period check, cost-centre allocation, presets, screens; withdraw (submitted to draft) is not in the approved plan and was removed (audit code 2113 and event kind 4 stay unused).
- Review evidence: PR-247-cash-vouchers-s2a-review (bound to e9f441c, request changes: M1 the account guard held only at READ COMMITTED, reproduced; M2 withdraw not in the plan; L1 to L4) and PR-247-cash-vouchers-s2a-delta-confirmation (bound to f1de4b0, approve; interleavings re-run: 0 accepted above READ COMMITTED as owner and as the real runtime role). The merged head bce3385 is f1de4b0 plus one commit that adds only the confirmation record.
- Hosted checks on the merged head bce3385 (REST, read 2026-11-28 before the merge): backend-build-test, postgres-integration, ci-guard, secret-scan, dependency-scan, docs-traceability and guard-selftest all success.
- History worth knowing: one commit (76ec3c9) came from a second owner session ("HASM Release 1 continuation": the submit route binds no body, so it cannot answer 413); it is preserved. The earlier hosted postgres-integration failures were five failing tests (two endpoint-count pins after the withdraw removal, the dump/restore catalog test N18 for the event CHECK, two new tests), not a stale registry; the catalog allowlist was not grown.
- Open Low: L5 (information), the 16 KiB limit declared on the submit route is never enforced because the route binds no body.

## PR lifecycle record (authoritative; REST 2026-11-29; refresh at milestones and before handoffs, no docs-only PR per small change)
Rules: docs/AUTONOMOUS-POLICY.md section 7. Owner of every row: Lead unless a subagent is named. CI is exact-head only; "n/r" = not read. Open PRs read by REST (list state=open): 238 and this refresh PR only.
| PR | Purpose | Head | State / review | CI (exact head) | Migrations / deps | Blocker and next action | Safe to continue |
|---|---|---|---|---|---|---|---|
| 238 | T2 slice A3 commit-time grant checks and epoch comparison (security) | 2ee2ae0 at the REST read (base 78bb2e8, last updated 2026-11-23; being prepared by an agent, so the head is moving) | Draft; being prepared; then an independent Opus security review with a record bound to the final head | stale (pre-main); n/r | provisional company 0039 (taken) -> company 0043 (being renumbered); registry per-class sum | Agent finishes renumbering and the merge of main, pushes; CI read on the exact head; Opus security review; merge SECOND of the security pair (234 is merged). Inert (activation closed). | prep only until the review |
| this refresh (docs/state-after-253) | handoff, status, progress and state-file refresh after PR 253; two Lows of PR 249 fixed in AUTONOMOUS-POLICY.md | see the PR | Draft; docs only; independent review per the merge policy | n/r | none | Review, then merge by the gate. | yes |

PRs 250, 249, 251, 252, 234 and 253 are merged (see "State of main"). Aging: PR 238 passed 72 h long ago (its blocker was the deferred security review; it is now being prepared); not closed (unique, valuable work).

## Activation restrictions (all CLOSED; none may be opened without the stated condition)
- Financial posting for cash and bank (D-214): closed until an independent accounting review and an independent security review. Slice S2b (approval, numbering, journal) must be built behind this gate.
- Short close (D-201, PR 244): inert in production; no production document type is registered as closable until the owner answers SHORT-CLOSE-READINGS.
- Replay execution (3.8D; D-190, D-191), revaluation execution, the method-conversion guard change (D-193, D-199): closed as recorded in docs/INTEGRATION-STATUS.md.
- Automatic backup deletion (4.3-ACT, D-227) and live restore cutover (CUTOVER-ACT, D-229): closed; activation only on the owner's instruction.
- Audit-head recovery (D-261 to D-263): production activation disabled until a named administrator, fresh MFA and second-person approval exist. (The link guard of PR 234 is merged; it is the detective guard, not the recovery.)
- Production deployment, release and paid services: closed (CLAUDE.md; D-239).

## Unresolved owner decisions
- OWNER-REVIEW, Phase 3.15 Purchasing (OPEN with the owner; one consolidated package, not asked one by one): the "Owner-review package" of docs/PHASE-3.15.md, questions Q-P1, Q-P3, Q-P4, Q-P5, Q-P7, Q-P8, Q-P11 and Q-P13, each with a fail-closed default. It does NOT block the Block A skeleton slices (S1 to S3). Prerequisite gap, stated in the plan: the physical and accounting tracks and the posted-business-transaction counting hook of Phase 3.13 are NOT on main, so Block B (S4a, S4 to S8) cannot start until they exist.
- SHORT-CLOSE-READINGS (register of docs/INTEGRATION-STATUS.md; OPEN since 2026-11-24; not blocking): Q1 the API can close named quantities, not only the whole remainder (recommendation in the register: restrict to the whole remainder unless partial closes are wanted); Q2 no rule separates the closer from the document's submitter or approver, while D-254 asks for segregation of duties (recommendation: the closer must differ from both); Q3 information.
- Withdraw for cash vouchers (submitted to draft): not built and not in the plan; raise it only if the owner wants it (no register item).
- Older open items are unchanged and listed in the register: RESERVATIONS-SCOPE, MIGRATION-ACCOUNT-PRIVILEGES, the owner questions of PR 188, REL-ACC (D-088), and the others named there.

## Known follow-ups recorded by reviewers (not yet done)
- PR 256 follow-up hardening slice (M-1 sibling and L-3): the already-merged `StockPostingService.PostInWorkAsync` has the same unguarded touched-mark and SAVEPOINT statements outside its savepoint (poison the work on failure, as `StockDocumentInWork` now does); L-3: the pre-existing shared commit path that commits a failed (aborted) transaction.
- PR 253 (delta confirmation, 4 Lows, not fixed; fix in the plan before S5 is implemented): N1 S5 cites a nonexistent Q-P12; N2 S5 depends on Q-P11 although the owner package says a fail-closed default exists (state one reading); N3 the READ COMMITTED wording of sections 7.1 and 12 is the 0039 guards (lines 76 and 110), not 0030; N4 the journal entries of the plan are labelled [APPROVED] though SRS 7.5, D-205 and the ROADMAP approve only the GRNI concept.
- PR 252 (4 Lows): L1 history shows the first 8 characters of the actor id; L2 cancel on a dirty form silently replaces the edited form; L3 inputs stay editable while a save is in flight; L4 the form total is a floating-point display sum (server total is authoritative).
- PR 250 (3 Lows): L1 update, submit and cancel return the full transfer to a caller holding the action but not view (unreachable today); L2 the base currency is not locked by a transfer (S3b MUST add the probe); L3 the isolation wording of docs/PHASE-3.14.md 5b holds for the 0040 and 0041 guards only.
- PR 234 (3 Lows): L1 the InsertRaw summary wording in AuditTestSupport; L2 the trigger function has no fixed search_path; L3 the system audit table has no TRUNCATE trigger (pre-existing; runtime role has no TRUNCATE privilege).
- PR 251 (3 Lows): focus kept on a tab after Back/Forward; unused `details.unsaved` keys; the inert-panel test selects the panel by index.
- PR 249 Lows: sections 1 and 4 of docs/AUTONOMOUS-POLICY.md are reworded by this refresh; the provenance Low (owner message of 2026-11-28 not verifiable from the repository) and the stale PR 250 row are closed by this refresh.
- PR 247: L5 (see above). PR 246: L1 (the base of PR 234 is given as the REST base, its fork point on main is cbaff77), L2 and L3 (snapshots superseded; addressed by this document).
- PR 241: L1 (`DatabaseDropAutovacuumTests` still depends on when the autovacuum launcher visits the database, 4-minute bound; a short `autovacuum_naptime` in the hosted service container would make it deterministic). L4 is accepted as recorded; L2 was fixed in the PR; L3 and L5 were done in PR 243.
- PR 243: L3 (for a primary root that is a file-system root, `RetentionInventory.Scan`, `ReplicaTombstones.PrimaryHashes` and `ReadInputsAsync` still receive the bare `RealPath` form; pre-existing, same reads as before).
- PR 244 (also recorded in docs/PHASE-3.13.md): second review L2 (a deadlock victim gets 409 `concurrent_change`, no retry in the service; no change requested); first review L2 (one idempotency key per creator is unique per line only), L4 (`document_short_closed` unreachable while D-075 stands: a test when D-075 changes) and L5 (three sums per line under the line locks: one grouped query).
- PR 245: L1 (focus happens before the selection is committed, so `aria-selected` is corrected by the render of the same key event; effect with a real screen reader not measured), L2 (controlled use with a vetoing owner: focus rests on an unselected tab), L3 (the hand-written tab strip of CompanyDetails.tsx still focuses inside `requestAnimationFrame`: see Next slices), L4 (two of the new tests are coupled to "Tabs schedules no frame"; informational).
- PR 242: its four Lows are addressed by this refresh (Low 1: the conflict state of the open rows is stated; Low 2: the two-state row of PR 241 is gone with the merge; Low 3: the class count behind the registry is given; Low 4: each state line names its source).
- Older: PR 232 L3 and L4 done in PR 243. PR 240 Lows: register consequence cells author-written and the ambiguous "section 13" reference stay open; docs/AUTONOMOUS-STATE.json and docs/AUTONOMOUS-PROGRESS.md are refreshed here for PRs 241 to 245 only (the pull requests merged between #48 and PR 240 are still not itemised there). PR 239 follow-up (list only referenced names in the generator scans). PR 237 L3 done in PR 239.

Session note: the old lead session used at most two short-lived agents at a time; the same limit is recommended for usage conservation.

## Next slices (each short, reviewed, inert where stated)
- DONE: Phase 3.13 short close (PR 244); Phase 3.14 S2a cash vouchers (PR 247); S3a cash transfers (PR 250); S4a shared screens for vouchers and transfers (PR 252); CompanyDetails on the shared Tabs (PR 251); audit-head link guard (PR 234); Phase 3.15 plan (PR 253).
- IN PROGRESS: PR 238 (T2 A3), renumbering to company 0043 by its agent, then the Opus security review.
- NEXT RECOMMENDED: Phase 3.15 Block A skeletons per docs/PHASE-3.15.md (S1 purchase foundation, S2 purchase order activation, S3 goods receipt and supplier invoice skeletons), one migration-carrying PR at a time and AFTER the PR 238 numbering is settled (next free company number then 0044); they need no owner answer. Fix the four PR 253 Lows in the plan first. Block B waits for 3.13 S3 and S4 and the owner package. S2b and S3b (cash approval, numbering, journal) wait for the D-214 gate and the independent accounting and security reviews.
- Audit-head recovery (option b, D-261 to D-263) builds on the merged PR 234 link guard.
- Identity integrity: S-2c part 2 (identity-tag bound to the reviewed report hash with per-record dispositions; owner-only audited recovery of rows with invalid tags), S-2b (MFA attempt log), S-1b (logout record), S-3 (access-row tags).
- T2 replay authorization: A3 (PR 238, open, see the lifecycle record), A4 (journal equality), A5 (tooling, read side). Activation stays closed.
- Executor: E2a (requirements T3/T4; correct the opcode name stsflda to ldsflda), E2b, E2c, E3.
- Backup: S8d-2; S8d-3 blocked on S4 and D-099. Audit-head recovery (option b) per D-261..D-263; production activation disabled until named administrator, fresh MFA and second-person approval exist.

## Owner decisions of 2026-11-23 (recorded once; not repeated here)
- D-261, D-262, D-263: audit-head recovery D1, D2, D3 (register item AUDIT-HEAD-RECOVERY-D1-D3; docs/AUDIT-HEAD-INTEGRITY-PLAN.md). The single-operator break-glass is for development and testing only; production activation stays disabled until named administrator, fresh MFA and second-person approval exist.
- D-264: off-machine backup protection, strict default kept (OFFMACHINE-ATTESTATION; docs/PHASE-4.3-S8D-PLAN.md).
- D-265: container/VM confirmation, strict default kept (CONTAINER-VM-CONFIRMATION; same document).
- D-266: identity tagging, conservative default kept (IDENTITY-TAGGING-DISPOSITION; docs/IDENTITY-INTEGRITY-PLAN.md; applies OD-3, D-242).
- D-267 (TEAM decision under D-048, not owner text; PR 244): implementation readings of D-201 for the short close (register item SHORT-CLOSE-READINGS: OPEN with the owner since 2026-11-24, one consolidated item with Q1 partial close, Q2 segregation of duties and Q3 information; not blocking; no production document type is registered as closable until the owner answers). Migration allocation of PR 244: company 0039 = short close, system 0041 = Commercial Document Closer; PR 234 took system 0042 and company 0042; PR 238 renumbers to company 0043.
- D-268 (TEAM decision under D-048, not owner text; PR 247, on `main`): implementation choices of Phase 3.14 slice S2a, cash vouchers without posting (per-voucher event table, update privileged, no preset and nobody can obtain the codes yet, body rules, no financial-history probe, counter-account re-check at approval in S2b, "open" = not cancelled, withdraw NOT built). Migration allocation: company 0040 = cash vouchers S2a (PR 247, merged); next free company 0041, system 0042.
- D-269 (TEAM decision under D-048, not owner text; PR 250, on main): implementation choices of Phase 3.14 slice S3a, cash transfers without posting (own event table, no line table, accounts immutable, update privileged and no preset, branch authorization on both accounts, account guard at READ COMMITTED only, audit codes 2130-2133). Migration allocation: company 0041 = cash transfers S3a, company 0042 and system 0042 = the audit-head link guard (PR 234).
- Next free decision ID: D-270.

Lead defaults applied under existing owner decisions (not owner text; unchanged by this record): S8d Q4 recovery-test window 35 days, configurable downwards only; Q5 existing notification means suffice while the gate is closed, the external channel of T2 D2 is an activation condition.

## Merge gate and working rules
- Merge only through the gate: exact-head green CI read by REST, every review record valid for its bound SHA (main's tools/verify/check-review-record.js), REST mergeable, merge with the head SHA. verify-head.js cannot run here because GitHub GraphQL is blocked; checks are read by REST.
- One PR merges at a time; the PostgreSQL registry title in backend.yml conflicts otherwise. A conflicted merge needs a reviewer's merge-only confirmation.
- Never self-merge protected files (CLAUDE.md, .github/required-checks.json, .github/secret-scan-allow.json, .github/CODEOWNERS, .github/workflows/verification.yml, tools/verify/**).
- Usage conservation: lead plus at most two active agents.

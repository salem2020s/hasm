# Consolidated owner decision package, 2026-12-09

**ANSWERED 2026-12-09** by the owner (direct instruction relayed by the lead); the answers are recorded in `docs/DECISIONS.md` D-527 to D-530 and the register entry OWNER-2026-12-09-ODP-ANSWERS of `docs/INTEGRATION-STATUS.md`. The body below is the original presentation, unchanged; where it says "Nothing is decided" it describes the state before the answers. Items whose exact protected change still needs separate authorization: ODP-07, 09, 10, 11, 15; ODP-22 stays pending.

Status: PRESENTATION ONLY (docs only). Nothing in this file is decided. No migration is added or allocated, no code, test, workflow or protected file is changed. Prepared at the owner's request of 2026-12-09 ("prepare the remaining owner decision packages with authoritative accounting references, recommended answers, alternatives and consequences"), from `origin/main` at `38ac71a8` (PR 670), by a Claude agent. Every "Recommended" entry is a proposal. Once you answer, the answer is recorded once in `docs/DECISIONS.md` and in the owner-decision register of `docs/INTEGRATION-STATUS.md` (`CLAUDE.md`), and the affected behaviour stays fail-closed until then.

## 0. How to read this package

- **Sources.** Each decision names the document it was copied from, so nothing here replaces the original. Where an original is long (OQ-8 with its SQL, the cash voucher migration 0064 text), this package states the question, options and consequences and LINKS to the original; it does not copy SQL.
- **Authoritative references.** Only what `docs/ACCOUNTING-REFERENCE-PLAYBOOK.md` (AR-n; sources S01 IAS 2, S02 IFRS 15, S03 IAS 21, S04 IAS 8, S05 IFRS 9, S06 IAS 7, S07 IAS 32, S14 Syrian Commercial Law 33/2007, S15 Income Tax Law 24/2003) and `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` (entries F-1, L-1, L-2, S-2, P1-n, OR-n) already cite is cited here, with their paragraph numbers. No standards text is quoted from memory. Where nothing in those two documents applies, the entry says **"reference not in repository"** and the recommendation is marked **TEAM JUDGMENT** (it is then a proposal about policy, security or workflow, not an accounting finding).
- **Standards status that applies to every IFRS reference.** The texts were read on `www.ifrs.org` but are not independently reviewed, and whether IFRS binds an unlisted Syrian entity is UNRESOLVED (F-1; requests R-02, R-03). So each IFRS-based recommendation holds for entities that apply IFRS and otherwise as accepted professional practice. No decision here is professionally validated (V-13, see ODP-24).
- **Classes.** MAND mandatory accounting requirement (for an IFRS-applying entity); CONF configurable accounting policy; BIZ business-workflow preference; SEC security or database-safeguard authorization; TECH technical; GOV governance.
- **"Needs migration / protected file".** A merged company migration is permanent (the loader refuses DROP; generated names are never reused). A protected file is anything on the "Never self-merged" list of `CLAUDE.md`. Both are stated per decision.
- **Assumptions are marked "ASSUMPTION".** Items I could not verify are marked "NOT VERIFIED".
- **Excluded, not asked again.** The PostgreSQL template-database design (PR 665, `docs/CI-DESIGN-PG-TEMPLATE-DATABASE.md`; the owner authorization already given is not re-asked; the PR is closed and merged, so no decision from it appears here); everything in section 5 of `docs/OWNER-DECISION-REPORT-3.13-2026-12-08.md` ("Already decided"); P1-1 to P1-10 as recorded in D-471 and D-472, except where a question is still open inside them.

## 1. Index

Order is the recommended order of answering (section 3). "Src" is the source document; OR = `OWNER-DECISION-REPORT-3.13-2026-12-08.md`.

| ODP | Decision (short) | Class | Src | Migration / protected file |
|---|---|---|---|---|
| 01 | Standing rule for additive migrations (two classes); S4d-5b wording; Q-5b-3 | GOV | OR-9; S4D-5B Q-5b-3 | No migration; changes a gate (needs your recorded decision) |
| 02 | Revenue date when the invoice carries the revenue (P1-1R) | MAND | OR-1 | No |
| 03 | Who can hold the commercial-accounting permissions (P3-9) | SEC | OR-16 | Yes: preset migration (system DB) or offline command; not on the CLAUDE.md protected list (a system migration under the migration rules) |
| 04 | Recovery permissions and identity rule (S4d-8 Q4) | SEC | OR-7 | No (code catalog) |
| 05 | May the re-creator of a cancelled COGS journal be its approver or poster (D-473) | SEC | OR-14 | No |
| 06 | Cash voucher migration 0064 (PR 662) and Q-A to Q-H | SEC / BIZ | PR 662 package | Yes: company 0064 (additive); Q-A/Q-H later function replacements |
| 07 | OQ-8, OQ-8b, OQ-8-alt, F9: third parent for tracking entries | SEC | OQ-8 package | Yes: migration plus two allowlist changes (merge only on your explicit instruction, `docs/DEVELOPMENT.md`) |
| 08 | OR-2 (i) activation of cumulative rounding B knowing 80 compositions are newly refused | CONF | OR-2; PR 650 | No migration; activation is S4d-8 |
| 09 | S4d-7 tax migration and second replacement of `f_8b49ace7`; tax on deliveries (Q-5b-5) | SEC / MAND | OR-10; S4D-5B Q-5b-5 | Yes: migration plus protected guard replacement |
| 10 | Slice 5k guard replacement: prerequisite questions 1-4 | SEC | OR-11; 5K check | Yes at presentation: protected guard replacement |
| 11 | A-2b additive tax category values | MAND / CONF | backlog row 17; D-520 | Yes: company migration changing CHECK 1..4 of 0022 |
| 12 | Below-minimum margin forces an approval round (OR-12; Q-S5b-7) | BIZ | OR-12; S5B | Possibly (role setting storage) |
| 13 | Margin cost source and cost snapshot (OR-13; Q-S5b-1, Q-S5b-6) | TECH / SEC | OR-13; S5B | Yes: migration unless cost is sealed at submit |
| 14 | Bonus lines: marker (Q-S5b-3), different-item bonus (Q-S5b-5), gifts (OR-18) | MAND | S5B; OR-18 | Only if a marker is chosen |
| 15 | Gap in guards 0055/0058 (reversal rows inserted in status 5 or 6) | SEC | OR-15 | Yes: one additive guard migration |
| 16 | Phase 3.16 sales questions Q-S1 to Q-S10 | BIZ / MAND | PHASE-3.16 | Only where stated |
| 17 | Phase 3.17 receivables/payables questions Q-R1 to Q-R11 | BIZ / MAND | PHASE-3.17 | Only where stated |
| 18 | Phase 3.8C reservations questions Q-R1 to Q-R9 | BIZ / TECH | 3.8C contract | The phase needs one additive company migration |
| 19 | Phase 3.12 retention: boundary per record kind (D-496) | BIZ / LAW | D-496; D-221; D-222 | No (a per-rule offset column would need one) |
| 20 | Foreign-currency base residual blocks the year end (OD-FIN-F) | MAND | OR-20 | No |
| 21 | Informational valuation columns (P1-14) | BIZ | OR-21 | Option A needs a migration |
| 22 | Data migration and opening balances, 12 topics (P1-15) | BIZ | OR-22 | Not decided here |
| 23 | V-10 / V-11: independent approver identity; protection of workflow and verify files | SEC | OR-23 | Not a repo change |
| 24 | V-13: professional validation and source supply | validation | OR-24 | No |
| 25 | Optional objections to settled items (OR-3 B, OR-4 B, OR-5 B, OR-6 B) | CONF / BIZ | OR-3 to OR-6 | Depends on option |

Items settled by your directions or the fail-closed default and NOT repeated as questions (object only if you disagree): OR-2 (ii), (iii), (iv); OR-3 A; OR-4 A; OR-5 A; OR-6 A; OR-8; OR-17; OR-18 same-purchase bonus; OR-19 (OR section 0 and 5).

---

## 2. The decisions

### ODP-01. Standing rule for additive migrations (OR-9), the S4d-5b wording, and Q-5b-3

- **Question.** May additive company migrations that sit inside an approved, reviewed design proceed under a two-class standing framework (Class A non-accounting additive objects proceed with independent review; Class B accounting, security, permission, audit and guard functions always need you), instead of one owner authorization each, and does the register wording "with its own authorization" for S4d-5b mean "recorded individually under D-354"?
- **Why it is yours.** It changes a database-safeguard gate (governance). `CLAUDE.md`: weakening a database safeguard needs the owner; it is not an accounting rule.
- **Options.** A. Status quo: one authorization each. B. Two classes (recommended by OR-9). C. Broad authorization (not recommended).
- **Recommended: B**, and state that the S4d-5b wording means "recorded individually under D-354". Reference: not an accounting question; **reference not in repository, TEAM JUDGMENT** (OR-9 entry of the standards register says "not a source question").
- **Consequences.**
  - Accounting: none directly; Class B keeps every accounting-relevant migration with you.
  - Security: database safety unchanged in every option (one migration PR at a time, independent database-safety review, migration tests, loader refuses DROP). B depends on trust in the classification, which is recorded in the migration ledger and reviewed. C is too wide.
  - Schema: none now.
  - Tests: none new; the migration guard tests stay.
  - Timeline: A causes many small questions and an idle migration slot; B removes that for Class A.
- **Q-5b-3 (inside this decision; NOT the same question as Q-S5b-3, the S5b bonus marker in ODP-14).** If the Fulfils link or sealed pricing cannot be read exactly by slice 5b, may a record column be added? Design default: no, 5b stays Pending (`docs/PHASE-3.13-S4D-5B-DESIGN.md` section 8). With B it would be a Class A recognized-amount record inside D-354's list and proceeds without a new question; with A it needs its own authorization. The design concludes 5b needs NO migration (migration 0053 suffices), so this only matters if that conclusion fails.
- **Fail-closed until answered.** Every 3.13 migration needs its own authorization (S4d-7, recovery record, S5b snapshot, 0055/0058 guard); S4d-5b stays Pending on the edge cases.
- **Unblocks (precisely per OR-9).** Under B only Class A objects (non-accounting additive objects) stop needing one owner authorization each: the S5b cost snapshot columns (ODP-13, OR-13 says "Class A under OR-9 B"), a bonus marker column (ODP-14; this Class A classification is the package's own reading, the S5b design only says "a migration under OR-9" without a class), and a 5b recognized-amount column inside D-354's list. Under B these stay Class B and STILL need you: the S4d-7 confirmation table and guard (ODP-09), the recovery record, the 0055/0058 guard migration (ODP-15), and the tax CHECK and posting matrix (ODP-11, accounting). So B does not remove your involvement from the migrations that matter most; it removes repeated questions for the smaller ones.
- **Migration / protected-file.** No migration. It changes a gate; record once in the register. It does NOT touch a protected file by itself.

### ODP-02. Revenue date when the invoice carries the revenue (OR-1, P1-1R)

- **Question.** When D-471 makes the invoice carry the single revenue entry for goods already delivered (separate mode), is that entry dated at delivery (transfer of control) or at invoice approval?
- **Why it is yours.** Two of your statements of 2026-12-07 differ and you recorded the conflict as open (D-472); the choice changes the period in which revenue and cost of sales land.
- **Options.** A. Confirm: invoice owns the single entry, dated at the transfer of control; the cross-period case (delivery in an earlier, closed period than the invoice approval) stays Pending in Release 1, companies directed to delivery-based recognition. B. Literal D-471: dated at invoice approval. C. Take shape 2 out of Release 1.
- **Recommended: A.** Reference: IFRS 15 paras 31 and 38 (revenue when control passes), paras 105 to 108 (contract asset before an unconditional right to payment, receivable after), IAS 2 para 34 (cost of sales in the same period as the related revenue); playbook AR-12 and AR-13; standards register OR-1. Applicability to non-IFRS Syrian entities: PENDING-EVIDENCE; the Syrian Civil Code on delivery was not read (R-01). Stated limit: the playbook says it does not settle OR-1 itself.
- **Consequences.**
  - Accounting: A dates revenue and the cost reclass at delivery; B dates them at invoice approval, which misdates revenue across period ends (departure from para 31 when periods differ); C changes nothing posted.
  - Security / integrity: A needs the pending-check derivation changed from document date to delivery date (technical); posted records are never repaired automatically (P1-12/13), so B's errors are hard to undo.
  - Schema: none in any option (slice 5i is planned without a migration).
  - Tests: A needs cross-period, duplicate-invoice and no-double-COGS tests (AR-13).
  - Timeline: A needs a reviewed design for the cross-period case before 5i code; B is quickest; C immediate.
- **Fail-closed until answered.** Shape-2 documents stay "accounting pending: trigger unresolved" and block the period close for a company configured "invoice-based, separate delivery"; slice 5i stays design-only.
- **Unblocks.** Slice 5i; recovery step R7 and shape-2 recovery (recovery design section 13); also 3.16 Q-S2 (ODP-16).
- **Migration / protected-file.** None.

### ODP-03. Who can hold the commercial-accounting permissions (OR-16, P3-9)

- **Question.** Preset roles exclude whole feature families (commercial accounting, purchasing, cash vouchers, transfers, reconciliation) and no roles editor exists, so nobody can obtain these codes; how should they become obtainable?
- **Why it is yours.** It is a security and authorization policy (privilege escalation guard).
- **Options.** A. Keep fail-closed. B. Widen the Company Administrator preset (reviewed migration). C. A dedicated preset per family plus an offline grant command (the migration 0036 pattern). D. Change `CanGrant` (removes an escalation guard; not recommended).
- **Recommended: C** for the families accepted for Release 1. **Reference not in repository, TEAM JUDGMENT** (security policy; no accounting source applies).
- **Consequences.**
  - Accounting: none (no posting effect).
  - Security: C keeps the administrator role unchanged and adds least-privilege presets; B broadens the administrator; D is rejected.
  - Schema: B and C are preset migrations on the system database; D needs no migration but weakens a guard.
  - Tests: real-role acceptance tests of 3.13 and 3.14 become possible only with B or C.
  - Timeline: without B or C nobody can acceptance-test 3.13 accounting with real roles.
- **Fail-closed until answered.** Nobody holds the codes (A).
- **Unblocks.** Real-role acceptance of 3.13, 3.14 (ODP-06), recovery permissions (ODP-04).
- **Migration / protected-file.** B and C need a system migration under the normal migration rules; preset roles are not on the `CLAUDE.md` never-self-merged list. The offline command is code.

### ODP-04. Recovery permissions and identity rule (OR-7, S4d-8 Q4)

- **Question.** Which permission codes govern recovery of a Pending document, and may an approver resolve their own document?
- **Why it is yours.** Separation-of-duties policy, same family as ODP-05 and P3-10 SoD-1.
- **Options.** A. New catalog-only codes `company.commercialaccounting.recover` and `...resolve`, held by no preset; an approver may not resolve their own document. B. Reuse `...approve`. C. One code plus four-eyes through the approval framework.
- **Recommended: A.** **TEAM JUDGMENT** (naming follows your P1-2 pattern in D-471; no accounting source applies).
- **Consequences.** Accounting: none. Security: A keeps duties separate. Schema: none (code-catalog entries). Tests: SoD tests per code. Timeline: R3 can be built with the codes but cannot be activated before the confirmation; the codes stay unobtainable until ODP-03 is answered.
- **Fail-closed until answered.** Recovery cannot be activated.
- **Unblocks.** Recovery slices R3 onward and S4d-8 activation.
- **Migration / protected-file.** None.
- **Pairing.** Answer together with ODP-05 and the SoD-1 answer so one identity rule applies everywhere (OR report order 3).

### ODP-05. Identity rule for re-creating a cancelled COGS journal (OR-14, D-473)

- **Question.** Must the re-creator of a cancelled COGS journal differ from the document approver and from the poster of the cancelled journal?
- **Why it is yours.** Internal-control policy; D-473 explicitly records that no identity rule was invented and left it to you.
- **Options.** A. Re-creator differs from approver and poster. B. Permission separation only (today). C. A plus four-eyes approval of the re-created journal.
- **Recommended: A**, consistent with your SoD-1 answer. **TEAM JUDGMENT.**
- **Consequences.** Accounting: no figure changes; the audit trail records every step in all options. Security: A closes the path where one person approves, cancels and re-creates the same journal; B leaves that gap; C is heavier. Operational: A needs at least two people in small companies. Schema: none. Tests: identity tests per path.
- **Fail-closed until answered.** Today's behaviour (B) remains; not blocking development but should be settled before release.
- **Unblocks.** Release readiness of re-creation (D-473).
- **Migration / protected-file.** None expected (service rule); a database-level rule would need its own migration (NOT VERIFIED).

### ODP-06. Cash voucher migration 0064 (PR 662, D-522) and questions Q-A to Q-H

- **Question.** May company migration 0064 (three tables, ten functions, twelve triggers; cash voucher approval, official number, journal link, voiding; inert behind the D-214 review gate) merge exactly as in `docs/PHASE-3.14-S2B-MIGRATION-0064-OWNER-PACKAGE.md` on branch `feature/a5-cash-voucher-s2b`, and how are Q-A to Q-H answered?
- **Why it is yours.** A permanent migration with new accounting and security guards; your direction 2026-12-09 is that 0064 does not merge before you approve the exact schema. Posting stays disabled (D-214) regardless.
- **Link, not copy.** The SQL and its dictionary are in the linked package (it may still change on that branch; read it at its reviewed head). I do NOT copy it here. Section 7 of that package holds Q-A to Q-H with its own recommendations; they are reproduced below only in summary.
- **Options for the migration.** A. Approve exactly as at the reviewed head. B. Refuse (the number 0064 is released; no cash voucher posting is built). C. Approve with conditions you state.
- **Recommended: A**, after the two independent reviews re-review the final head. Reference: playbook AR-17 (receipt/payment vouchers: Dr cash / Cr AR, Dr AP / Cr cash) and AR-18 (transfers), IFRS 9 recognition and derecognition principles (S05 paras 3.2.3, 3.3.1 as cited there); D-157, D-211, D-212, D-213, D-214, D-254, D-259 in the repository.
- **Consequences.**
  - Accounting: the package guarantees one journal entry per voucher, independent approver, official number, funds check at approval (D-213), void kinds 1 and 2; no voucher is approved because the review gate has no rows.
  - **Existing flows change on merge, NOT behind the gate** (its section 3): (1) the D-259 cash-account deactivation guard is active immediately: a cash or bank account with a non-zero posted balance or a pending journal line can no longer be deactivated; (2) a share lock on the cash account row is taken for EVERY journal-line insert on a cash-bound ledger account, so ordinary journal postings on cash accounts now serialize with deactivation and with payment approval; (3) an extra probe on every cash voucher UPDATE and a key test on every journal entry INSERT/UPDATE; (4) a guard on journal line INSERT for entries owned by a voucher. Approving "exactly as reviewed" accepts these changes to existing flows (read section 3 of that package at its reviewed head; it may change).
  - Security: gate enforced by PostgreSQL for every writer; runtime role SELECT-only on the review table; nobody holds the permission codes.
  - Schema: forward-only, additive; no DROP, no function replaced; if later changed, a new migration is needed.
  - Tests: listed in section 5 of that package (PostgreSQL lifecycle, funds, gate, guard and runtime-role tests plus unit tests; not re-counted here).
  - Timeline: PR 662 stays Draft until you answer; the migration number 0064 stays reserved for it, so 3.13 migrations that the earlier OR report placed at 0064 follow it (ASSUMPTION: the lead re-allocates in `docs/INTEGRATION-STATUS.md`).
- **Q-A to Q-H (summary of that package; recommendations are the package's own).**
  - **Q-A** rejection of a submitted voucher back to draft: rec. a later migration 0065 replacing the 0040 guard via the function-replacement allowlist; alternative none (no rejection ever). Needs protected allowlist change later.
  - **Q-B** approval-policy engine for vouchers (D-212): rec. extend `UsesApprovalPolicies` in a separate slice before the gate opens; alternative open the gate with only the independent-approver rule (D-212 not fully met).
  - **Q-C** Cash Approver preset (D-254): rec. offline-granted, MFA, privileged preset in its own PR; alternative none works (nobody can hold the codes). Related to ODP-03.
  - **Q-D** soft-closed period at approval (D-157): rec. keep refusing (stricter than D-157) or add the existing soft-closed permission check (service only).
  - **Q-E** bank overdraft facility (D-213): rec. keep box and bank identical, no facility, refuse; alternative model the facility (new master data, own migration).
  - **Q-F** re-check D-213 at journal posting and refuse manual journals that overdraw the cash account: rec. build before the gate opens (additive trigger or service rule, own review); alternative accept the residual gap.
  - **Q-G** how the two reviews are recorded and the gate opened: rec. one audited offline `Hasm.Admin` command plus a revocation decision; alternative insert by hand on the owner connection.
  - **Q-H** loosen the deactivation rule: rec. after Q-A-style approval replace the 0040 account guard; alternative keep (restrictive, safe).
- **Fail-closed until answered.** The gate parts are inert; the changes listed above are not. Cash voucher approval and reversal answer 409 `cash_posting_not_enabled`; vouchers stay draft, submitted or cancelled; Phase 3.14 posting and Block B of 3.15 stay blocked.
- **Unblocks.** Cash voucher posting (after the gate is opened by ODP-06 Q-G and the reviews), 3.14 cash transfers posting, and downstream 3.17 receipts/allocations.
- **Migration / protected-file.** Yes: company migration 0064. The package says no protected file changes except the PostgreSQL test registry number; that row lives in `.github/workflows/backend.yml`, which is not on the `CLAUDE.md` never-self-merged list, and an expected-count increase is a normal change. Q-A and Q-H need later allowlist entries; `docs/DEVELOPMENT.md` makes those merge only on your explicit instruction.

### ODP-07. Third parent for tracking entries (OQ-8, OQ-8b, OQ-8-alt, review finding F9)

- **Question.** May the tracking-entry table receive a third, mutually exclusive parent (a line of a posted stock adjustment) so that the NET of a counted tracked item can be booked with tracking entries, and may the existing exactly-one-parent CHECK (`k_b908b6a3`) be replaced through one narrow allowlisted `DROP CONSTRAINT`?
- **Why it is yours.** It replaces a security guard function a second time and introduces the first allowlisted DROP CONSTRAINT precedent (database-safeguard weakening class).
- **Link, not copy.** Full exact text, tests and risks: `docs/OWNER-PACKAGE-OQ-8.md` (its section 4 SQL is NOT repeated here).
- **Options.** A. Approve OQ-8 and OQ-8b as presented (guard replacement plus one checksum-bound DROP CONSTRAINT). B. Approve the third-parent need but choose OQ-8-alt (a separate adjustment tracking-entry table, no DROP; several security-function replacements instead). C. Refuse (the package's fail-closed default).
- **F9 sub-choice (only if A or B).** The "written in the posting transaction" condition uses the 32-bit `xmin`; residual risk after about 4.3 billion further transactions. F9-a: accept and record the residual (reconciliation and commit-time sum check still hold); F9-b: store the full 64-bit transaction id in a new nullable column filled by default and compare that (additive; NOT VERIFIED).
- **Recommended: A** (the plan's line 184 recommendation, and the package's), with **F9-b** if the reviewers cannot confirm xmin safety, else F9-a. Reference: playbook AR-05 (net attribution of a tracked stocktake, S01 para 34 loss expense; "tracked net posting remains refused until OQ-8 authorization; this document does not approve the protected guard"), D-490, D-491, D-485. The choice between A and B is a security-engineering judgment: **reference not in repository, TEAM JUDGMENT.** The package states B's full behavioural analysis is NOT VERIFIED.
- **Consequences.**
  - Accounting: no cost entry, journal or costing change comes from tracking entries (plan T5); quantity is neither created nor lost (line sums at commit plus 0057 reconciliation).
  - Security: A is one function replacement and one DROP precedent; B avoids the DROP but rewrites several readers of the ledger and splits the ledger (rejected in D-491).
  - Schema: A adds two nullable columns, a foreign key, a replaced CHECK, an index and a commit trigger; permanent; the CHECK cannot be restored.
  - Tests: allowlist and catalog drill tests, raw-SQL adversarial tests, all on the isolated 5433 cluster (package section 7).
  - Timeline: one migration PR at a time; number allocated by the lead (next free after 0064 for A).
- **Fail-closed until answered.** No third parent; a non-zero net of a tracked item stays refused (`tracked_adjustment_posting_not_available` with the gate ON, `tracked_item_not_supported_yet` with the gate OFF); zero net posts nothing.
- **Unblocks.** S4a part 2 (tracked stocktake net posting) in Phase 3.8C.
- **Migration / protected-file.** Yes: a company migration plus changes to `ApprovedFunctionReplacements.cs`, a new constraint-drop allowlist file and pinned lists in `MigrationGuardTests`. These are not on the `CLAUDE.md` never-self-merged list, but `docs/DEVELOPMENT.md` (allowlist procedure) says the PR merges only on your explicit instruction, so your answer must be quoted in the PR.

### ODP-08. Cumulative rounding B: activation knowing 80 compositions become newly refused (OR-2 (i), PR 650)

- **Question.** Do you confirm option B (cumulative rounding of gross and discount separately) for delivery revenue at activation (S4d-8), knowing the PR 650 measurement: of 5,670 band-1 compositions A refuses 399, B refuses 168 (88 of them also refused by A), so 80 compositions are refused by B that A accepted?
- **Why it is yours.** OR-2 says your wording "cumulative allocation" (D-472 P1-3) already selects B and "object only if you disagree"; but that is explicitly NOT an approval to activate, and the 80 newly refused compositions are a behaviour change you have not seen. The report's own correction: B is not a subset of A.
- **Options.** A. Keep per-event rounding (399 refused, all on non-final events, Pending until recovery). B. Cumulative gross and discount rounded separately (168 refused; D-353's own example net 1/-1/1 still refused). C. Cumulative rounding of the net plus a defined gross/discount split rule (0 refused on non-negativity; the split rule is undesigned and is a new D-351 rule).
- **Recommended: B**, activated only with S4d-8 recovery (so the 168 stay Pending, not lost). Reference: IFRS 15 paras 73 and 74 govern allocation only and contain no rounding rule; playbook AR-14 (net 100 in thirds 33.33, 33.34, 33.33; "gross and discount independent rounding can still yield negative interim net; do not silently fix"); D-350 Q9, D-351, D-353, D-472 P1-3. No source in the repository prescribes the rounding method: **TEAM JUDGMENT** for the choice of B over A; C needs a designed rule and your approval.
- **Consequences.**
  - Accounting: totals per order line are identical in every option; only the split between parts and periods differs, by at most one minor unit per part. C would also change gross/discount presentation per delivery (D-351 matter).
  - Security / integrity: unchanged; allocations stay deterministic and recomputable from the sealed snapshots.
  - Schema: none; variant B already exists inert (PR 650, no caller selects it).
  - Tests: pinned by `RevenueRoundingMeasurementTests`; activation tests belong to S4d-8.
  - Timeline: no work waits on this except the activation choice.
- **Fail-closed until answered.** Per-event rounding (A) stays the default; B is inert code.
- **Unblocks.** The S4d-5b activation choice and S4d-8 sizing.
- **Migration / protected-file.** None.

### ODP-09. S4d-7 tax wiring: migration, second guard replacement, and tax on deliveries (OR-10; Q-5b-5)

- **Question.** May S4d-7 proceed with (1) one additive migration (audited tax-trigger confirmation record plus guard change), (2) a second, separate replacement of the protected function `f_8b49ace7` sequenced after slice 5k, and (3) what is the position on tax recognition on deliveries, non-base currency and fractional minor units (Q-5b-5)?
- **Why it is yours.** A migration outside D-354, a protected-safeguard change, and tax policy; your OQ-4 answer requires a company-specific audited confirmation, never enabled globally.
- **Options (OR-10).** A. Authorize the S4d-7 migration under the usual gates; acknowledge a second body for `f_8b49ace7`, presented like 5k, after 5k. B. One combined replacement lifting both refusals. C. Defer taxed sales documents beyond first activation.
- **Q-5b-5 options.** A. Keep deliveries with tax, non-base currency and fractional minor units Pending (design default, no new capability). B. Design tax-on-delivery with the S4d0 matrix first.
- **Recommended: A** for OR-10 and A for Q-5b-5. Reference: IFRS 15 para 47 (transaction price excludes amounts collected for third parties, for example some sales taxes: output tax is a liability), IAS 2 para 11 (recoverable taxes excluded from inventory cost), playbook AR-10 and AR-11 (illustrative only). No Syrian indirect-tax law or tax-rounding rule is in the repository (requests R-04, R-05; AR-11 S16 is an announcement, PENDING-EVIDENCE): the Syrian applicability is **reference not in repository**; the sequencing choice A over B is **TEAM JUDGMENT** (A keeps each irreversible review small).
- **Consequences.**
  - Accounting: until S4d-7 every taxed sales document stays Pending; only untaxed or explicitly categorized documents post. With S4d-7 output tax posts per the confirmed trigger and each invoice is reconciled.
  - Security: loosening a guard cannot be undone except through another allowlist procedure; B couples two independent features in one irreversible change.
  - Schema: one additive company migration.
  - Tests: confirmation table, tax rounding fail-closed, `JudgeReconciliation`.
  - Timeline: after ODP-01, after 5k (ODP-10), after P1-9 (done, D-520); it shares the one-migration slot.
- **Fail-closed until answered.** Every taxed sales document stays Pending.
- **Unblocks.** Taxed sales and purchases in 3.13 and, through it, 3.15/3.16 taxed documents.
- **Migration / protected-file.** Yes: migration plus protected guard replacement `f_8b49ace7` (allowlist procedure, `docs/DEVELOPMENT.md`).

### ODP-10. Slice 5k: replacement of `f_8b49ace7` and the four prerequisite questions

- **Question.** Four questions from `docs/PHASE-3.13-5K-PREREQUISITE-CHECK.md`: (1) may 5k proceed without slice 5i, with shape-2 types staying refused? (2) must the future production facts provider return an unresolved shape for every separate-mode document until 5i exists? (3) is the existing combination (Pending plus posting guard plus whole-quantity reclass) sufficient as "no longer the only guard against a stranded K", or must the KC remainder check be built before 5k merges? (4) which gates are required before the 5k merge versus allowed in the stated interim state (the check names the D-348 recovery path and the 3(h) race as unbuilt; update: D-523 satisfies the approval-path part of the 3(h) race, so only the recovery re-run path remains open)?
- **Why it is yours.** The protected-guard authorization of OQ-A / D-471 P1-4 stays with you; there is no advance authorization. Q3 and Q4 decide how much risk the interim state may carry.
- **Options and the check's defaults.** Q1: A yes for BUILDING the branch (the plan's own condition 3), merge still needs conditions 5 and 6; B 5k waits for 5i (which waits on ODP-02). Q2: A yes (fail closed); B no. Q3: A not sufficient until the independent reviewer says so; B sufficient. Q4: A both required; B accept the interim state (guard lifted, flag closed, nothing postable) explicitly at presentation.
- **Recommended: Q1 A, Q2 A, Q3 A, Q4 A.** These are the check's own fail-closed defaults. Reference: IAS 2 para 34 supports reclassifying cost to the revenue period without duplicating it (OR-11); otherwise **TEAM JUDGMENT** (protected-guard risk posture; the check says "this is not an accounting rule question").
- **Consequences.** Accounting: a COGS account that differs from the stock issue counter becomes possible; cost is reclassified atomically, never duplicated (D-322 S4-2; D-336). Security: irreversible loosening, mitigated by the exact-body presentation and line-by-line review. Schema: 5k itself needs the guard replacement migration (the earlier plan assumes no new tables). Tests: production-composition test that shape 2 cannot occur and `ClearingEnabled` stays false; recorded database-safety review of the whole posting path. Timeline: building continues; merge waits.
- **Fail-closed until answered.** 5k is built but not merged; the COGS refusal in the guard stays.
- **Unblocks.** The COGS clearing path (shape 1), ODP-09 sequencing, S4d-8 activation.
- **Migration / protected-file.** Yes at presentation: protected function replacement; you are asked once, with the exact body.

### ODP-11. A-2b: additive tax category values (OPEN-2026-12-08-P1-9-CATEGORIES, D-520)

- **Question.** Should "outside scope" and "not tax-registered" become enforced, reportable tax treatments through additive treatment values (a company migration changing the CHECK 1..4 of migration 0022 and the posting matrix), instead of today's NotApplicable rule on a company-defined tax code?
- **Why it is yours.** Tax-policy classification affects reporting and requires a permanent migration; D-472 P1-9 requires explicit categories.
- **Options.** A. Keep today's behaviour (status quo; the source's second option): categories distinguished only by the company's tax code; the snapshot cannot tell outside-scope, not-registered and not-applicable apart. B. Add the two values by a company migration (the source's first option; enforced and reportable). C. **The package's own addition, not in the source:** defer until the Syrian tax categories are known.
- **Recommended: B**, because your direction D-472 P1-9 requires explicit "outside-scope" and "not-tax-registered" categories, and A and C both leave them unenforced; B is conditional on ODP-07 (or an equivalent allowlist for a CHECK change) because the migration guard refuses every DROP except NOT NULL. Option C leans against D-472 P1-9 and is shown only because the Syrian category definitions are **reference not in repository** (R-04/R-05), which might make you want to wait. Reference: playbook AR-11 ("distinguish exempt/zero/not subject, refuse missing rule", illustrative). TEAM JUDGMENT.
- **Consequences.** Accounting: with B each category is enforced and reportable; with A reporting must rely on tax codes. Security: none new. Schema: B changes a CHECK (the same DROP CONSTRAINT problem as ODP-07: the migration guard refuses every DROP except NOT NULL, so a CHECK replacement needs a constraint-drop allowlist; NOT VERIFIED whether 0022's CHECK can be widened additively). Tests: per-category posting and snapshot tests. Timeline: B needs the CHECK-change route (ODP-07 precedent or a separate allowlist) first.
- **Fail-closed until answered.** Current behaviour stays; no migration is started.
- **Unblocks.** Backlog row 17 (per-category treatment enforced and reportable); S4d-7 reporting detail.
- **Migration / protected-file.** B: company migration; a CHECK change needs an allowlist entry, which merges only on your explicit instruction (`docs/DEVELOPMENT.md`); NOT VERIFIED whether 0022's CHECK can be widened another way.

### ODP-12. Below-minimum margin forces an approval round (OR-12; Q-S5b-7)

- **Question.** With margin action RequireApproval, must a line below the minimum margin force an approval round even when no approval policy matches (Q-S5b-7: and which role holds the margin exception, configured where)?
- **Why it is yours.** A business workflow and internal-control choice; the SRS wording ("an exceptional approval according to policy", `docs/SRS.md` section 8) allows both readings and the agent default D-057 is not your decision.
- **Options.** A. Yes: a flagged line forces an approval round with an explicit approval record, never auto-approved. B. No: the configured policies alone decide.
- **Recommended: A**, with a role setting required (Q-S5b-7 default: no role configured means a flagged approval is refused `margin_exception_role_not_configured`). Reference: **reference not in repository** (no standard governs approval routing; standards register OR-12), **TEAM JUDGMENT** (the plan `docs/PHASE-3.13.md` Q9 recommends A).
- **Consequences.** Accounting: none (management information; the official valuation stays the costing ledger). Security: A is stronger control; B lets a below-minimum sale pass when no policy matches (a control weakness you accept only by choosing B). Schema: the role setting may need storage (a migration under ODP-01). Tests: S5b branch tests (design `docs/PHASE-3.13-S5B-DESIGN.md` section 6: one branch changes with the answer). Timeline: S5b is the last 3.13 slice, low urgency.
- **Fail-closed until answered.** S5b stays unbuilt; today's behaviour is unchanged.
- **Unblocks.** S5b approval branch and the margin exception stage.
- **Migration / protected-file.** Possibly a migration for the role setting; no protected file.

### ODP-13. Margin cost source and cost snapshot (OR-13; Q-S5b-1; Q-S5b-6)

- **Question.** Is the cost used for margin the costing engine's unit cost of the item in the line's warehouse at approval (sealed into the document snapshot), may a company migration store that snapshot, may the cost instead be sealed at submit (Q-S5b-1) to avoid the migration, and are services, non-stocked lines and returns "not computed" (Q-S5b-6)?
- **Why it is yours.** The migration needs authorization (class per ODP-01); sealing at submit trades a possibly stale cost against a migration; the margin on returns/services is a business definition.
- **Options.** Cost source: A. current engine unit cost at approval (direct mode: actual issue cost known in the same transaction) sealed in the snapshot (team default). B. Last purchase price (depends on undecided P1-14, not recommended). C. "Not computed" until a later phase. Snapshot timing: approval (needs migration) versus submit (no migration, possibly stale). Q-S5b-6: not computed (default) versus a defined cost.
- **Recommended: A; snapshot at approval; Q-S5b-6 not computed.** Reference: IAS 2 para 25 and IFRS for SMEs 13.18 (FIFO or weighted average, same formula for similar inventories), so the engine's formula cost keeps margin consistent with the official valuation (standards register OR-13); the example 1,000.00 / 110 = 9.0909.. per unit, price 12.00, margin 2.91 (24.24 percent). The sealing-timing choice is **TEAM JUDGMENT.**
- **Consequences.** Accounting: none on postings or valuation. Security / integrity: snapshot sealed in the approval transaction must not slow it. Schema: new columns on the line or a new table (cannot be undone, only added to). Tests: `cost_unavailable` on insufficient stock, `cost_changed` defence in depth. Timeline: after ODP-01 and ODP-12. The 6-decimal engine limit (Q-S5b-2) is a team technical choice and is not asked.
- **Fail-closed until answered.** No migration; margin under Block or RequireApproval stays refused `cost_unavailable`.
- **Unblocks.** S5b approval-time sealing.
- **Migration / protected-file.** Yes (snapshot columns) unless sealed at submit; no protected file.

### ODP-14. Bonus lines and gifts: marker (Q-S5b-3), different-item bonus (Q-S5b-5), gifts and zero-value goods (OR-18)

- **Question.** How is a same-purchase bonus line identified (inferred from item, unit, warehouse and price 0, or an explicit marker needing a migration), and what allocation basis applies to a bonus of a different item, mixed baskets, bonus tax treatment, and genuinely zero-value gifts?
- **Why it is yours.** The marker is a schema choice; the others are accounting treatments for which no source read gives a basis (PENDING-EVIDENCE).
- **Options.** Marker: A. inferred only when unambiguous, else refused (default, no migration). B. explicit marker column (migration under ODP-01). Different-item/mixed/gift: A. refuse `receipt_amount_required` (default) until evidence; B. you direct a basis now (needs the Syrian tax and professional input).
- **Recommended: Marker A; others A (refuse).** Reference: IAS 2 paras 10 and 11 (cost of purchase, trade discounts deducted; the allocation of one purchase cost over all units including same-purchase bonus units is an INFERENCE, supported by your direction P1-5; playbook AR-23: 1000 / 110 = 9.090909.. per unit; the playbook states gifts and zero-value receipts are NOT settled by IAS 2). Syrian tax view of free goods: **reference not in repository** (R-08); the marker choice is **TEAM JUDGMENT.**
- **Consequences.** Accounting: same-purchase bonus allocation proceeds under P1-5; gifts stay refused (no invented valuation or revenue). Security: none. Schema: B adds a marker column (permanent). Tests: distinguish true zero from missing amount; exact total. Timeline: low urgency.
- **Fail-closed until answered.** Refusal `receipt_amount_required` for the unsupported shapes.
- **Unblocks.** Part B of the S5b/S3e bonus allocation design.
- **Migration / protected-file.** Only if a marker is chosen; no protected file.

### ODP-15. Gap in guards 0055 and 0058 (OR-15)

- **Question.** Should one additive guard migration judge every INSERT of a reversal row regardless of status, closing the case where a direct database writer inserts an early-dated reversal row already in status 5 or 6?
- **Why it is yours.** A guard migration (database-safeguard class); both reviews rated the gap Low.
- **Options.** A. One additive migration (new trigger, no function replaced). B. Accept and document.
- **Recommended: A**, low priority after the 3.13 migrations. Reference: Commercial Law 33/2007 Art. 17 supports the guarantee of books without erasure but says nothing about database privileges (standards register OR-15); the migration is **TEAM JUDGMENT.**
- **Consequences.** Accounting: none on normal postings; strengthens the P1-6 audit-trail guarantee against direct writers. Security: exploiting needs direct-insert privilege that already bypasses the posting gate; status 6 rows have no ledger effect. Schema: permanent new trigger; needs a narrow body and an accept test for legacy rows. Tests: raw-SQL status 5/6 insert. Timeline: after the 3.13 migrations.
- **Fail-closed until answered.** The theoretical gap remains.
- **Unblocks.** Clean closure of P1-6 R3 guard coverage.
- **Migration / protected-file.** Yes: one additive guard migration; Class B under ODP-01 B.

### ODP-16. Phase 3.16 sales questions Q-S1 to Q-S10

Source: `docs/PHASE-3.16.md` section of open questions. Common facts: why it is yours: each is a business workflow or an accounting policy with no approved rule (the SRS names the feature but gives no rule), so the team may not invent one. Fail-closed meanwhile: the stated default in each row (all are refusals or inert hooks). Unblocks: the corresponding part of 3.16 sales documents. Migration / protected file: none decided here; a row that needs one says so. Alternative in each row is the opposite of the default unless written otherwise; consequences of the alternative are TEAM JUDGMENT (new workflow, design and independent review needed before code).

| Q | Question | Options (A is the fail-closed default) | Recommended (A) and reference |
|---|---|---|---|
| Q-S1 | Quotation lifecycle: expiry, conversion to an order, re-pricing after expiry | A. No expiry or re-pricing; conversion creates a new order carrying the quotation number as text; an approved quotation is never edited. B. Real expiry, a converting link kind (a registry and possibly a migration question) | A. Reference not in repository (SRS names quotations, no lifecycle); TEAM JUDGMENT |
| Q-S2 | Which sales document types carry revenue, and in which shape may each company run in Release 1 | A. Direct invoice and symmetric delivery-based pair only; shape 2 closed until ODP-02. B. Add shape 2 after ODP-02 | A. IFRS 15 paras 31, 38, 105-108; AR-12, AR-13; D-322 |
| Q-S3 | Cash, credit and mixed payment: who owns the cash voucher at sale approval | A. Only credit sales post; cash and mixed refused until the voucher linkage is defined and D-214 lifted. B. Define the voucher linkage now (needs ODP-06) | A. AR-17, AR-25; D-211 Q3 forbids an invented receivable/advance posting |
| Q-S4 | Manual price or discount override: permission, reason list, approval threshold | A. Refused by default; when enabled, a dedicated permission, mandatory reason, audit event, independent approval for every override. B. Threshold-based approval | A. Reference not in repository (SRS 8 requires permission and reason, no threshold); TEAM JUDGMENT |
| Q-S5 | Credit limit behaviour (warn, block, require approval; base) | A. Hook inert in 3.16; no sale blocked by an invented rule (decided together with 3.17 Q-R6 in ODP-17). B. Block or approval now with a stated base | A. Reference not in repository; TEAM JUDGMENT |
| Q-S6 | Sales representatives: commission, targets, change after approval | A. Reference only, sealed at approval; no commission calculation. B. Commission in Release 1 | A. Reference not in repository; TEAM JUDGMENT |
| Q-S7 | Invoice-level discount, rounding difference, document-total rounding | A. Refuse `invoice_level_adjustment_not_supported` as in 3.15 Q-P13. B. Allow with a line-allocation rule (future enhancement; D-351) | A. IFRS 15 paras 73, 74 give allocation only; AR-14, AR-15; D-351 |
| Q-S8 | Return settlement: credit receivable, refund liability, or cash payout, and who chooses | A. Credit the customer control account only; refund or payout is a separate 3.17 action. B. Refund liability or cash payout in 3.16 | A. AR-24 (IFRS 15 B20-B27; IAS 2 para 34): Dr sales returns / Cr AR or refund payable; expected-return model outside approved scope needs a prospective design |
| Q-S9 | Sales of tracked items (lots, serials, expiry) and of reserved stock | A. Refuse tracked items; no reservation (D-257). B. Allow after ODP-07 and ODP-18 | A. AR-04 (cost formula versus lot identity); D-256, D-257 |
| Q-S10 | Retrospective discounts, rebates, price corrections after posting, contract modification | A. Refuse; any correction is a return plus a new document. B. Design contract modification | A. AR-15; reference: IFRS 15 modification paragraphs are cited in the playbook only through AR-15; no approved design |

Consequences common to every A: no schema change, no new accounting rule, fewer features in 3.16; consequences of a B: new design, review, and in some rows a migration. Timeline: per `docs/PHASE-3.16.md`, Q-S1 gates S2, Q-S2 gates B2 and B3, and Q-S3 gates B2 and B6; the other questions gate only their named slice.

### ODP-17. Phase 3.17 receivables and payables questions Q-R1 to Q-R11

Source: `docs/PHASE-3.17.md`. Same common block as ODP-16 (yours because the SRS names the feature without rules; A is the fail-closed or inert default; B alternatives need a design and review; alternatives and consequences of B are TEAM JUDGMENT).

| Q | Question | Options (A is the default) | Recommended (A) and reference |
|---|---|---|---|
| Q-R1 | Per-party ledger: derive from documents and allocations, or add a party reference to journal lines | A. Derive; no journal schema change; unattributable control-account movement is a reconciliation finding. B. Add a party column to journal lines (migration) | A. Reference not in repository (SRS 10); AR-26 (aggregate subledger equals control account) |
| Q-R2 | Allocation approval: approver, threshold, voucher before its own approval | A. Independent approver always; only approved vouchers and documents; no threshold. B. Threshold-based | A. AR-26; TEAM JUDGMENT for approver rule |
| Q-R3 | Advances, unallocated excess, customer deposits: classification | A. Explicit counteraccount only (D-211 Q3); no advance mapping until approved; unallocated stay open credit items. B. Approve an advance mapping | A. AR-25 (IFRS 15 paras 105-108; IFRIC 22 paras 4, 8-9 as cited): customer advance is a contract liability, supplier advance an asset; refundable deposits may differ |
| Q-R4 | Credit and debit notes: separate types or reuse of return types; settle without cash; approver | A. Notes link to the original, capped by its remaining amount; settle only through an approved allocation; no cash effect. B. Separate document types | A. AR-22 (purchase returns and credit notes), AR-24 |
| Q-R5 | Currency differences on settlement | A. Refuse `fx_settlement_not_supported` until 3.18. B. Define interim rule | A. IAS 21 paras 23, 28 (3.18 target rule; AR-29); see ODP-20 |
| Q-R6 | Credit-limit enforcement (warn, block, approval; base; override permission) | A. Record-and-warn without refusal; no sale blocked. B. Block or approval with stated base | A. Reference not in repository; TEAM JUDGMENT (answers 3.16 Q-S5 too) |
| Q-R7 | Ageing buckets, ageing basis, statement layout | A. Due date; configurable buckets (default 0, 30, 60, 90 days a display setting); layout belongs to 3.26. B. Invoice date basis | A. AR-26 (age by contractual due date) |
| Q-R8 | Impairment, write-off, bad debt in Release 1 | A. Out of scope; recorded compliance gap; no automatic write-off or loss allowance. B. Build an allowance | A. AR-27 (IFRS 9 paras 5.5.8, 5.5.15-17, B5.5.35: lifetime expected credit loss under full IFRS; ageing alone is not a complete model; if outside Release 1 log a compliance gap) |
| Q-R9 | Customer and supplier offset | A. Out of scope; no hidden netting; no AR/AP offset entry. B. Authorized offset | A. AR-28 (IAS 32 para 42 and AG38B; legal enforceability; Syrian enforceability needs review) |
| Q-R10 | Late-payment interest, early-payment discounts, dunning | A. Out of scope. B. Define | A. Reference not in repository; no approved source |
| Q-R11 | Whether the due date of invoices is sealed at approval | A. Prerequisite P-TERMS (sealing slice in 3.15 and 3.16 Block A) built first; until then listed "no due date" and aged nothing. B. Seal later | A. AR-26; plan lines 3.15:48 |

Common consequence note: Q-R8 and Q-R9 A are "no scope" answers that leave compliance gaps for a full-IFRS entity (AR-27), which belong in the V-13 validation (ODP-24). Q-R5 and ODP-20 should be answered consistently.

### ODP-18. Phase 3.8C reservations questions Q-R1 to Q-R9

Source: `docs/PHASE-3.8C-RESERVATIONS-CONTRACT.md` (contract section of open questions). These are business-visible technical parameters and workflow rules for stock reservations; the contract marks several OPEN. Whether the reservations phase should be built at all before 3.13 closes is a roadmap order choice for you (Q-R9). Alternatives are the opposite of the default; consequences of alternatives are TEAM JUDGMENT; reference: reservations are not an accounting measurement (**reference not in repository**; AR-04 and AR-06 only for the tracked/expiry parts).

| Q | Question | Default (A) | Alternative (B) |
|---|---|---|---|
| Q-R1 | Who creates and releases reservations; may one user release another's | Warehouse-scoped permission pair; release by creator or holder of the release code | Wider or narrower rights |
| Q-R2 | Is an expiry mandatory; default period and maximum (OPEN) | Mandatory; company-configurable default 24 hours (technical default), maximum 30 days | No expiry |
| Q-R3 | May tracked (lot, serial, expiry) items be reserved, at what level | Refused for tracked items until a lot/serial allocation design | Reserve at lot level (design needed; AR-04: lot picked need not equal cost layer) |
| Q-R4 | Is a reservation consumed by a fulfilling document | No automatic consumption; manual release then issue | Define linkage (a new workflow, D-257) |
| Q-R5 | Cross-warehouse allocation or reallocation on transfer | None; one warehouse per reservation | Allow |
| Q-R6 | Does the low-stock alert keep using physical on-hand | Yes; alert unchanged, available shown beside it (D-300 (b)) | Alert on available |
| Q-R7 | May any stock-reducing posting override a reservation, and the interplay with the negative-stock exception (OPEN) | Never override; refuse `stock_reserved`. CAUTION from the contract: this default would also block a system-required reversal (for example the reversal of a receipt, `InventoryCostingService.cs:533`) and a posting approved under the negative-stock exception; re-examine with you when answered, not settled | Privileged audited override |
| Q-R8 | Database backstop (deferred trigger on cost entries) in addition to the application guard | No; application guard under the position lock, proven by two-session tests | Add backstop (a migration; revisit if review finds a bypass) |
| Q-R9 | Phase boundary: split roadmap 3.8C from a new reservations phase | Split (the plan's recommendation) | Keep in 3.8C |

- **Recommended: the defaults A, with Q-R7 answered by you explicitly because the default is known to conflict with reversals.** TEAM JUDGMENT.
- **Consequences.** Accounting: none (reservations create no entries; plan T5-like rule: no cost entry). Security: Q-R1 and Q-R7 are the authorization points. Schema: the reservations feature itself needs one additive company migration (a new table, an index, guard triggers, grants; contract section 9, "Does implementation fit without a migration? NO"), class per ODP-01 (guard triggers and grants lean to Class B); Q-R8 B would add a further trigger. Tests: two-session races for the guard. Timeline: reservations are not on the critical path of 3.13.
- **Fail-closed until answered.** No reservation feature is built beyond the contract; no stock-reducing posting is overridden.
- **Unblocks.** The reservations phase and 3.16 Q-S9 reserved-stock answer.
- **Migration / protected-file.** The phase needs one additive company migration (number allocated by the lead); not decided here and no protected file named.

### ODP-19. Phase 3.12 retention: related-record boundary per record kind (D-496)

- **Question.** For each attachment subject kind (today `local_party`, `inventory_item`; later documents), which legal or fiscal boundary governs when removed attachments may become eligible for deletion, and who supplies the date once documents become attachment subjects?
- **Why it is yours.** D-221 (your text) makes the legally applicable basis the later boundary; D-496 recorded that the team may not classify master-data kinds legally, so both kinds are Unknown and nothing is eligible (purge stays disabled).
- **Options.** A. Keep Unknown (preserve indefinitely; no kind is ever eligible) until a legal opinion exists. B. Adopt ten years after the relevant year-end closing for document-linked kinds, and Unknown for master data. C. Treat master-data kinds as removal-based only (rejected by D-496 as a legal classification needing you). D. A per-rule fiscal offset column set by a company-approved policy (needs a migration and an owner-set period).
- **Recommended: A for every kind until V-13 gives a period** (the safe default; ASSUMPTION: you may prefer B once documents become subjects). Option B's ten years is **TEAM JUDGMENT by analogy**, not a legal finding: Commercial Law 33/2007 Art. 19 (as recorded in L-1) concerns keeping the BOOKS for ten years after closing, not attachments or invoices, and Income Tax Law Art. 14(c) (L-2) only requires producing accounting documents and invoices and states NO period. **No source in the repository gives a retention period for attachments or invoices**; amendments and executive instructions were not read; applicability needs V-13.
- **Consequences.** Accounting: none directly. Security / legal: A is the safe retention-heavy default (storage growth); B risks deleting too early if the by-analogy reading is wrong (mitigated by "never shorten retroactively" in D-221 and legal-hold checks). Schema: none for A and B (D-496 is code-only); D needs a migration. Tests: a classification test already forces a deliberate class per new kind. Timeline: low; purge is disabled.
- **Fail-closed until answered.** `legal_basis_unknown`: nothing eligible, nothing deleted.
- **Unblocks.** Any purge feature and attachment retrieval design (D-222 R-Q3).
- **Migration / protected-file.** None for A, B, C; D needs a migration.

### ODP-20. Foreign-currency base residual blocks the year end (OR-20, P1-11, OD-FIN-F)

- **Question.** Do you confirm that years with a foreign-currency balance whose base residual is not zero stay blocked until Phase 3.18 (the D-459 guard), including a pure per-line rounding residual at an unchanged rate?
- **Why it is yours.** D-459 records OD-FIN-F as open; D-472 covers P1-1 to P1-10 only.
- **Options.** A. Confirm the interim guard; 3.18 implements retranslation of monetary items and designs the residual case. B. Request a different rule (a new design).
- **Recommended: A.** Reference: IAS 21 para 23(a) (monetary items translated at the closing rate), para 28 (exchange differences in profit or loss in the period they arise), para 16 (inventories and prepayments are non-monetary) and IFRS for SMEs 30.9 and 30.10; AR-29 and AR-30. The text does NOT settle a rounding residual at an unchanged rate (not an exchange difference); applicability to non-IFRS entities is PENDING-EVIDENCE.
- **Consequences.** Accounting: the year end is blocked for affected companies until 3.18 (safe, visible). Security: none. Schema: none. Tests: `YearEnd_WithBaseResidual_Blocked` exists; 3.18 tests are listed in the register. Timeline: B delays 3.18.
- **Fail-closed until answered.** The guard stays in force.
- **Unblocks.** Closes OD-FIN-F; lets Q-R5 (ODP-17) and 3.18 design proceed on a confirmed basis.
- **Migration / protected-file.** None.

### ODP-21. Informational valuation columns (OR-21, P1-14)

- **Question.** How are the informational "last purchase price" and "average cost as of a past date" defined (D-319 versus OD-4)?
- **Why it is yours.** Conflicting requirements and a business definition of management information.
- **Options.** A. Adopt OD-4 as written (needs an additive migration for price validity history; waits for purchasing). B. Data-available definitions now (latest posted receipt on or before the date; informational running average; labelled informational). C. Ship quantities and the official book value only.
- **Recommended: B, with C as the fallback per column.** Reference: IAS 2 paras 25 and 36 cover only the official valuation (cost formula, disclosures); such columns are outside IFRS measurement provided they never feed statements (standards register OR-21). The choice among A, B, C is **TEAM JUDGMENT.**
- **Consequences.** Accounting: none if columns never feed statements in any option (test `InformationalColumns_NeverFeedStatements`). Security: none. Schema: A needs a migration. Tests as named. Timeline: low for 3.13; affects RR-2 informational columns only.
- **Fail-closed until answered.** Columns not shipped.
- **Unblocks.** RR-2 informational columns; also reduces dependence of OR-13 option B.
- **Migration / protected-file.** A: migration; B, C: none.

### ODP-22. Data migration and opening balances, twelve topics (OR-22, P1-15)

- **Question.** Which options do you choose for the twelve topics of `docs/OWNER-DECISION-PACKAGE-DATA-MIGRATION-2026-12-03.md` (scope and formats, cutover and historical scope, opening versus effective history, GL/AR/AP/inventory reconciliation, currency and rounding, tax (topic 6), original references and numbering, trial and licensing (topic 8), authorization and segregation of duties, evidence retention, backup and recovery, post-cutover corrections)?
- **Why it is yours.** Business workflow with accounting content and professional validation; overwrite and automatic posting stay unauthorized.
- **Link, not copy.** The package holds each topic's options; it is NOT re-copied here (12 topics would double the length).
- **Recommended.** Accept the package's recommendations for topics 1-5, 7 and 9-12; answer topics 6 and 8 separately (LATEST package row P1-15). Reference: IAS 8 paras 41-42 (prior-period errors found during migration are restatements, not silent edits); IFRS 1 / SMEs Section 35 NOT read for this task: **reference not in repository** for first-time adoption (playbook AR-40, AR-41); the retention topic relates to Commercial Law Art. 19 (ODP-19); the rest is **TEAM JUDGMENT.**
- **Consequences.** Accounting: opening balances posted with controlled reconciliation; any rounding or tax topic needs ODP-08/09/11 consistency. Security: segregation of duties (topic 9). Schema: none decided here. Tests: per package. Timeline: Phase 3.27 (Critical) and the R5-C wizard beyond the read-only pilot stay blocked.
- **Fail-closed until answered.** Read-only pilot only; no overwrite, no automatic posting.
- **Unblocks.** Phase 3.27 and the wizard.
- **Migration / protected-file.** None decided here.

### ODP-23. V-10 and V-11: independent approver identity; protection of workflow and verify files (OR-23)

- **Question.** Do you keep V-10 and V-11 open and release-blocking (agent PRs are authored as the owner, so GitHub cannot require an approval the author cannot give; the GitHub App holds Workflows write that you cannot currently reduce), and will you ask Anthropic (P2-3) for a reduced-permission app or a separate identity?
- **Why it is yours.** Release security acceptance; protected-file governance.
- **Options.** A. Keep open and release-blocking for HASM 1.0 (recorded, internal development only accepted); you ask the provider. B. Accept the residual risk for release. C. Move agent identity to a separate account with reduced rights (needs your GitHub administration).
- **Recommended: A.** **Reference not in repository, TEAM JUDGMENT** (security governance; no accounting source applies).
- **Consequences.** Accounting: none. Security: A keeps the residual risk visible; B signs it off; C removes it. Schema: none. Tests: none. Timeline: release-only.
- **Fail-closed until answered.** Both stay release acceptance blockers.
- **Unblocks.** Release 1 readiness (not any development slice).
- **Migration / protected-file.** None in the repository.

### ODP-24. V-13 professional validation and source supply (OR-24)

- **Question.** Will you arrange a qualified Syrian accounting specialist (and, optionally, supply the listed documents) to validate the package of `docs/ACCOUNTING-STANDARDS-AND-REFERENCES.md` before commercial Release 1?
- **Why it is yours.** Only you can engage a professional; no agent may claim validation.
- **Options.** A. Arrange validation before commercial Release 1 and supply the documents of `docs/ACCOUNTING-EXTERNAL-RESEARCH-REQUESTS.md` (R-01 to R-09: Civil Code sale articles, Companies Law 29/2011, auditing-profession law, indirect-tax law and rounding, Ministry of Finance accounting rules, Commerce Ministry instructions, Arabic IFRS terms, gift inventory, validation). B. Release internally only (no commercial release).
- **Recommended: A**, starting with R-01 to R-05 because they gate ODP-02, ODP-09, ODP-11, ODP-14 and the F-1 applicability question. TEAM JUDGMENT.
- **Consequences.** Accounting: converts PENDING-EVIDENCE items to resolved or corrected ones; may overturn a recommendation in this package. Security: none. Schema: none. Tests: none. Timeline: external; the long pole for commercial Release 1.
- **Fail-closed until answered.** Every Syrian-specific question stays PENDING-EVIDENCE.
- **Unblocks.** Commercial Release 1 acceptance; the evidence behind ODP-02, 09, 11, 14, 19, 22.
- **Migration / protected-file.** None.

### ODP-25. Optional objections to settled items (OR-3 B, OR-4 B, OR-5 B, OR-6 B)

You need not answer these. Each is settled by your earlier direction or the fail-closed default; this table shows what choosing the alternative would mean.

| Item | Settled answer | Alternative and consequence | Reference |
|---|---|---|---|
| OR-3 Q1: approved, stock-issued document that cannot be posted exactly | A: stays Pending, blocks the close (D-351) | B: audited permissioned gross/discount split choice by an accountant; needs a new design and a stored resolution record (a migration); C "resolve without revenue" is rejected (contradicts IFRS 15 para 31, IAS 2 para 34) | D-351; OR-3 |
| OR-4 Q2: may recovery cancel an approved document that issued stock | A: no; correction by a return or credit document (P1-7, O-3) | B: cancel class B documents with reversal of stock and journals; a new workflow, stock reversal semantics NOT VERIFIED | Commercial Law Art. 17 (books without erasure); IAS 2 para 34 |
| OR-5 Q10: mapping version for a recovered revenue | A: refuse on mismatch (fail closed) | B: the recorded version of the COGS leg governs (mirrors D-473 and the clearing design "recorded version") | No standard governs (IAS 8 para 13 concerns policies); TEAM JUDGMENT |
| OR-6 Q3: new revenue attempt after a Reversed revenue journal | A: no (D-327 status quo) | B: new key suffix; changes D-327, duplicate-revenue risk | IAS 8 paras 41-42; Commercial Law Art. 17 |

---

## 3. Prioritised order (what unblocks the most work first)

1. **ODP-01** (migration framework): under B it moves only the Class A migrations (S5b snapshot, bonus marker, any 5b column) off your desk; ODP-09, 11 and 15 stay with you either way. Its rank rests on being a single governance letter that ends repeated migration questions and settles the S4d-5b wording, not on unblocking the large slices; if you prefer to rank by work unblocked, ODP-02 and ODP-03/04/05 come first.
2. **ODP-02** (revenue date): one letter; unblocks slice 5i, recovery R7 and 3.16 Q-S2; backed by IFRS 15 paras 31, 38, 105-108.
3. **ODP-03 then ODP-04 and ODP-05** together (permissions and the one identity rule): without them nobody can acceptance-test 3.13 or 3.14 accounting with real roles.
4. **ODP-06** (cash voucher migration 0064): PR 662 is ready and waiting; it gates 3.14 posting, 3.17 cash allocation and Block B of 3.15 context; Q-A to Q-H can stay fail-closed as recommended.
5. **ODP-07** (OQ-8): unblocks tracked stocktake net posting (S4a part 2); independent of 3.13.
6. **ODP-10 then ODP-09** (guard `f_8b49ace7`: 5k first, tax second); **ODP-08** (activation of rounding B) alongside.
7. **ODP-11** (tax categories), **ODP-12 to ODP-15** (S5b margin, bonus, guard gap): low urgency, S5b is the last 3.13 slice.
8. **ODP-16 to ODP-18** (3.16, 3.17, reservations questions): answer when those phases become the next dependency-ready work; all defaults are safe.
9. **ODP-19 to ODP-23** whenever convenient; ODP-20 is one letter; ODP-22 blocks 3.27 only.
10. **ODP-24** (arrange the V-13 validation) in parallel from now: it is the long pole for commercial Release 1 and for every PENDING-EVIDENCE item. ODP-25 needs no answer.

Top three: **ODP-01** (governance, cheap, fewer repeated questions), **ODP-02** and **ODP-03/04/05** (these two unblock the most slices). ODP-06 and ODP-07 are the two waiting migration PRs/designs and follow immediately.

## 4. One-page answer sheet

Fill the last column with an option letter (or "recommended" or "refuse"). "Rec." is the preparing agent's proposal, not a decision.

| ODP | Source id | Rec. | Option letters (see section) | Your answer |
|---|---|---|---|---|
| 01 | OR-9 (+ Q-5b-3 of the S4d-5b design) | B | A status quo, B two classes, C broad | |
| 02 | OR-1 | A | A confirm date at transfer of control, B invoice date, C drop shape 2 | |
| 03 | OR-16 | C | A fail-closed, B widen admin, C presets plus offline grant, D CanGrant | |
| 04 | OR-7 | A | A new catalog codes, B reuse approve, C one code plus four-eyes | |
| 05 | OR-14 | A | A differ from approver and poster, B permission only, C A plus four-eyes | |
| 06 | PR 662 (migration) | A | A approve as reviewed, B refuse, C with conditions | |
| 06 Q-A to Q-H | PR 662 | as package | per package section 7 (per-letter answers) | Q-A _ Q-B _ Q-C _ Q-D _ Q-E _ Q-F _ Q-G _ Q-H _ |
| 07 | OQ-8 / OQ-8b | A | A approve both, B OQ-8-alt, C refuse | |
| 07 F9 | OQ-8 review F9 | F9-b if unconfirmed else F9-a | F9-a accept xmin residual, F9-b 64-bit column | |
| 08 | OR-2 (i) | B | A per-event, B cumulative gross/discount, C cumulative net plus split rule | |
| 09 | OR-10 | A | A migration plus second replacement after 5k, B combined, C defer taxed documents | |
| 09 Q-5b-5 | S4D-5B | A | A keep Pending, B design tax-on-delivery | |
| 10 Q1 | 5K check | A | A build now merge later, B wait for 5i | |
| 10 Q2 | 5K check | A | A yes, B no | |
| 10 Q3 | 5K check | A | A not sufficient, B sufficient | |
| 10 Q4 | 5K check | A | A both gates required, B accept interim state | |
| 11 | A-2b | B | A keep, B add values by migration, C (package's own) defer until sources | |
| 12 | OR-12 | A | A force approval, B policies decide | |
| 12 Q-S5b-7 | S5B | no role = refuse | per design | |
| 13 | OR-13 | A, at approval | A engine cost, B last purchase, C not computed; seal at approval or submit | |
| 13 Q-S5b-6 | S5B | not computed | not computed or defined cost | |
| 14 Q-S5b-3 (S5b bonus marker; not Q-5b-3 of ODP-01) | S5B | A | A inferred, B marker | |
| 14 Q-S5b-5 / OR-18 | S5B, OR-18 | A | A refuse until evidence, B you direct a basis | |
| 15 | OR-15 | A | A additive guard migration, B accept | |
| 16 | Q-S1 to Q-S10 | all A | per row A or B | Q-S1 _ Q-S2 _ Q-S3 _ Q-S4 _ Q-S5 _ Q-S6 _ Q-S7 _ Q-S8 _ Q-S9 _ Q-S10 _ |
| 17 | 3.17 Q-R1 to Q-R11 | all A | per row A or B | Q-R1 _ Q-R2 _ Q-R3 _ Q-R4 _ Q-R5 _ Q-R6 _ Q-R7 _ Q-R8 _ Q-R9 _ Q-R10 _ Q-R11 _ |
| 18 | 3.8C Q-R1 to Q-R9 | all A (Q-R7 you decide) | per row A or B | Q-R1 _ ... Q-R9 _ |
| 19 | D-496 | A | A unknown, B ten years after closing (team judgment by analogy), C removal only, D offset column | |
| 20 | OR-20 | A | A confirm guard, B other rule | |
| 21 | OR-21 | B (C fallback) | A OD-4, B data-available, C official only | |
| 22 | OR-22 | accept 1-5, 7, 9-12 | topics 6 and 8 answered separately | |
| 23 | OR-23 | A | A keep open, B accept risk, C separate identity | |
| 24 | OR-24 | A | A arrange validation and supply sources, B internal release only | |
| 25 | OR-3 to OR-6 | no objection | object per item | |

Count: 25 decisions (ODP-01 to ODP-25); sub-questions: ODP-06 has 8 (Q-A to Q-H) plus the migration approval, ODP-10 has 4, ODP-16 has 10, ODP-17 has 11, ODP-18 has 9, ODP-07 has the F9 sub-choice.

## 5. NOT VERIFIED and sources not found in the repository

- No IFRS or Syrian text was re-read for this package; every paragraph reference is as cited by the playbook or the standards register. Nothing is independently reviewed or professionally validated.
- Not in repository (marked "reference not in repository"): Syrian Civil Code articles on delivery and sale (R-01), Companies Law 29/2011 (R-02/R-03), Syrian indirect-tax law and rounding rule (R-04/R-05), Syrian view of gifts and free goods (R-08), IFRS 1 / SMEs Section 35 for the migration topic, any rule on approval routing, credit limits, reservations, quotation lifecycle, commission, or security governance. For those the recommendation is TEAM JUDGMENT.
- The PR 662 package and branch may change; only its Q-A to Q-H summary and its stated scope are reproduced; its SQL was not re-reviewed here.
- Whether the preset-role files, the PostgreSQL test registry and the allowlist files are on the protected list in every case (ODP-03, ODP-06, ODP-07, ODP-11) is NOT VERIFIED; the PR that carries each change states it.
- Migration numbers: 0063 is S4a (D-490), 0064 is reserved to PR 662 (per its package; `docs/INTEGRATION-STATUS.md` line 541 still names 0064 as next free), so any later migration here follows it. The lead allocates.
- 3.16, 3.17 and 3.8C rows summarize only the question and the plan's default; the "alternative" (B) for those rows, including the bare B cells of ODP-18 such as "Wider or narrower rights" and "Allow", is a plain inversion of the default, not a designed option.
- The ten-year retention figure in ODP-19 option B is team judgment by analogy to the books rule (Art. 19 concerns books, not attachments).

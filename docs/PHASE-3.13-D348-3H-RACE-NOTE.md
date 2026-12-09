# D-348 3(h): the issue-counter re-read race on the approval path (investigation note)

Date 2026-12-09. Scope: investigation plus a pinning test. No migration, no accounting rule, no guard or allow-list change, no production code change.

## 1. The reported race

D-348 (3)(h) records: the revenue effect reads the latest inventory accounting version unlocked (`CommercialAccountingService.ReadIssueCounterAsync`, `ORDER BY version_no DESC LIMIT 1`, called from `CommercialRevenueAccountingEffect.ApplyAsync`), while the stock posting of the SAME approval read the latest version earlier (`StockPosting`, `InventoryAccountingService.ReadAsync` / `ResolveAsync`). The approval transaction is READ COMMITTED, so a version committed between the two reads would make the judge (S4d-3 COGS equality: COGS account == issue counter K) compare against version V2 while the issue journal was booked with K of V1. D-348 asked to close it "before S4d-8 by judging against the version the stock posting used"; `PHASE-3.13-S4D-8-RECOVERY-DESIGN.md` 5.2 item 6 and `PHASE-3.13-5K-PREREQUISITE-CHECK.md` condition 6 carry it as open for the approval path.

Concrete interleaving that WOULD be wrong (mapping COGS = K1):
1. T1 (approval of a direct invoice) takes its locks, the stock posting reads version V1 and books the issue journal on K1.
2. T2 (`InventoryAccountingService.SaveAsync`) inserts V2 with K2 and commits.
3. T1 runs the revenue effect, reads V2, `JudgeCogsEquality(K1, K2)` gives `cogs_clearing_not_supported`, the approval aborts (or, in the opposite case, a stale equality is accepted although the posting used another K).

## 2. Finding: the interleaving cannot occur; the race is already closed by serialization

Step 2 cannot commit between steps 1 and 3 (it waits for T1 to commit). Two independent mechanisms, both verified by reading and by experiment:

* Company branch advisory lock (`CompanyBranchService.LockKey1/2`, "HBRC"). The approval takes it first (`CommercialDocumentService.Execution.cs`, `LockBranchFirstAsync`, lines 22-35, for every type with a physical effect, a role or sources) and holds it to commit (`pg_advisory_xact_lock`); the stock posting takes it too (`StockPosting.cs` line 272). `SaveAsync` takes the same lock before inserting a version (`InventoryAccounting.cs` line 243, `InventoryPolicyImpact.LockAsync`, added by PKG-FIN-04 / D-464, which postdates D-348).
* Per-company audit-chain advisory lock (`AuditTrail.cs` line 125, one hash chain per company). The approval appends its first audit event before the stock posting and the revenue effect; `SaveAsync` appends the `Saved` audit event before committing, so it must wait for the approval's transaction. This holds for every audited business mutation.

* Audit-chain unique sequence (third serializer). The save's audit insert waits on the approval's uncommitted audit row of the same chain and, once the approval commits, fails with 23505 (reviewer evidence); so even without any advisory lock the save cannot commit during the approval.

Version rows are append-only (no UPDATE, `INSERT` only grant, `CompanyRuntimePrivileges.cs` line 101) and `SaveAsync` is the only writer. A document without a physical effect has no stock posting in the transaction, so there is nothing for its judge to disagree with.

Experiment (isolated 5433 cluster): a decorator in front of the revenue effect starts a second session that saves inventory accounting version 2 while the approval is open. First attempt (the decorator awaited the save) hung and timed out: the save blocked on the approval. Final test: the second session is observed waiting on an advisory lock in `pg_stat_activity`, the approval judges on version 1 and succeeds, and only after the approval commits does version 2 commit.

## 3. Reachability today

`ClearingEnabled` is false in production and production registers an EMPTY accounting-effect registry (D-348 (1)), so the revenue effect never runs in production; the race is not reachable in production. In the test composition it is not reachable either, for the reasons of section 2. The physical effect already re-checks the version when clearing is on (`CommercialDirectOutboundEffect.cs`, `accounting_configuration_changed`). The recovery re-run (S4d-8 design 5.2 item 6) is a different case (the posting happened in an EARLIER transaction) and is NOT closed by this note: it still needs the recorded-version rule in that design.

## 4. Fix options considered

| Option | What | Lock-order consequence | Decision |
|---|---|---|---|
| A. Nothing in production code; pin the serialization by a test | Two-session test (added) | none | chosen (D-523): the approval-path race is closed |
| B. Judge against the version the posting used: read `StockPosting.AccountingVersionId` through the event's stock document, then `IssueLineRecordWriter.CompanyCounterOfVersionAsync` | read only, no lock | none | not kept for the approval path: it changes nothing observable while the serialization holds. It is the natural implementation of the recovery re-run rule (S4d-8 design 5.2 item 6), where the posting is in an earlier transaction, and may be added there |
| C1. Take `HIAC` FOR SHARE in the approval BEFORE the branch lock | the order `SaveAsync` uses (HIAC, then branch lock): consistent, no deadlock | acceptable but adds a lock to every approval for a case already excluded; not needed |
| C2. Take `HIAC` in the approval AFTER the branch lock | inverts `SaveAsync` (HIAC then branch lock): deadlock, aborted by PostgreSQL | rejected |

## 5. Mutation evidence (corrected)

* Removing ONLY the `SaveAsync` branch lock: the test still passes, because the audit-chain advisory lock still serializes. This is expected and no extra test is needed: the audit chain is mandatory for every company business mutation (a mutation without an audit event is refused by `CompanyAuditedTransactions`), so the serialization does not depend on the branch lock; the branch lock's own purpose (the PKG-FIN-04 policy judgement) belongs to `InventoryPolicyGuardTests`.
* Removing BOTH advisory locks (local, reverted) does NOT remove the serialization: the third serializer (audit-chain unique sequence, section 2) still blocks the save, which fails with 23505 after the approval commits. The test fails there only at its "blocked on an advisory lock" assertion, i.e. the test's detection query, not because the race appeared.
* Oracle-level check (reviewer mutant): a second session that commits a version 2 row with a different issue counter by a raw INSERT during the approval makes the approval refuse `cogs_clearing_not_supported`, and the test fails; so the approval-outcome oracle detects a genuine mid-approval commit.

## 6. Test and registry

`CommercialRevenueEffectTests.D348_3h_a_second_session_saving_...` (company PostgreSQL, isolated 5433 only). Registry: class 17 -> 18, total 2753 -> 2754 in `.github/workflows/backend.yml` (the registry numbers only).

## Questions for the owner

None for this item: no accounting rule, migration or guard change is involved. Decision D-523 records that the D-348 3(h) gate is satisfied by serialization for the APPROVAL path only; the RECOVERY re-run variant stays an S4d-8 item. Whether 5k may rely on that is condition 6 of `PHASE-3.13-5K-PREREQUISITE-CHECK.md` (fail-closed default there unchanged: both gates required until the owner accepts).

# PostgreSQL expected-count registry request for the reservation-resolution SQL store facts (DP-02 bookkeeping; NOT applied)

> RENUMBERED (D-668, 2026-12-15): company numbers in this document follow the dense numbering 0077 report designer (was 0078), 0078 stock reservations (was 0079), 0079 recurring template (was 0080), 0080 reversal dimension guard (was 0081), 0081 FX rate sources (was 0082), 0082 indexed audit evidence (was 0086). The scratch placeholders 0077/0083/0084/0085 named in older text are no longer needed (0076..0082 are contiguous). Hashes quoted here are the CURRENT ones of the r6 package; counts are unchanged.

`.github/workflows/backend.yml` is protected and is NOT edited here. Date 2026-12-15. Nothing was executed (PG NOT RUN: the authoring VM must not run PostgreSQL facts); the count comes from source discovery and equals `dotnet test --list-tests` of the built integration project in a throwaway patched tree (11 discovered, 0 build errors).

## 1. Patch
`patches/pg-tests-resv-resolution-store.patch`, sha256 `97e63319dd5f7ec1b0bbfea2cf70c1ba9384fbf9bb131b64c7b98a1a6a8d9411`: ONE new file `tests/integration/Hasm.Database.IntegrationTests/ReservationResolutionStoreFacts.cs` (tests only, no SQL, no migration, no protected file). It needs the tree that carries, in order: the S6 patch, placeholders 0077/0083/0084/0085, the six chain patches 0077..0082 (0078 REQUIRED: the facts read and write the reservation, request, approval and selection tables) and `integration-pins-0077-0082.patch`; it is independent of `pg-tests-qr7-guard.patch` and of `pg-tests-0077-0082.patch` (the throwaway tree used here carried the latter; the new file uses only the base harness `NegativeStockTestBase`). It also needs the store source `src/backend/Hasm.Infrastructure/Inventory/Reservations/SqlReservationResolutionStore.cs` (branch `claude/resv-resolution-sqlstore`).

## 2. New class and count (source discovery of `[PostgresFact]`, no theories)
| Class | Facts | Kind | Harness |
|---|---|---|---|
| ReservationResolutionStoreFacts | 11 | PostgresFact | NegativeStockTestBase (owner connection writes the reservation rows; the service and the store run through the audited transactions) |

## 3. Proposed registry line (NOT applied; raise-only)
```
                # reservation-resolution SQL store facts (patch pg-tests-resv-resolution-store.patch; company chain 0078 required); count by source discovery, NOT YET EXECUTED, the lead verifies with cloud-validate.sh and corrects the line if discovery or execution differs
                "ReservationResolutionStoreFacts": 11,
```
Header total: raise by 11 on top of the value at apply time (3800 after the S6, 0077-0082 and Q-R7 guard requests gives 3811; recompute from the actual base when applying).

## 4. What each fact proves
1. Request: request row, frozen selection row with revision, shortfall, requester from the caller, request time equal to the transaction instant the service saw, one audit event 1136, the reservation untouched, `FindResolutionAsync` reads it back.
2. Refusals write nothing: no conflict, unknown reversal, reservation of another position, and the default (fail-closed) reversal source; row counts, audit and positions unchanged.
3. A second pending request for the same reversal is refused under the lock.
4. Approve: approval row, both reservations Released with release kind 2, `resolution_ref` = the approval id, releaser = approver, revision 2, release reason; audit 1137 once and 1135 twice; a second approval is `resolution_not_pending`.
5. Requester and reversal author refused, nothing changes.
6. An impossible reversal (poster false) and a throwing poster roll back approval, releases and audit.
7. A selected reservation released meanwhile gives `resolution_stale` (application check) and nothing is written.
8. Two concurrent approvals: exactly one executes (position lock), the other is `resolution_not_pending`.
9. The request blocks while another transaction holds the engine's position row `FOR UPDATE` and completes after it commits.
10. A new request for the same reversal after the first was approved is accepted (review L-3).
11. An expired reservation never counts toward the shortfall (same predicate as the Q-R8 posting guard, review M-2).

## 5. Not covered (honest list)
- The 0078 database-level refusals (maker-checker trigger, same-transaction approval refusal, selected set frozen in the request transaction) are the 0078 migration's own facts; here they are only reachable through the store, which never attempts them.
- The reversal source is a test double (report gaps G-1, G-2); no real mandatory-reversal path is exercised.
- Runtime role (review L-1): the 0078 protected patch (D4-M1) grants the needed privileges, but the facts write as the owner of the disposable database, so a missing grant is NOT detected here; a PostgresRoleFact is required before activation (TODO in the facts class).

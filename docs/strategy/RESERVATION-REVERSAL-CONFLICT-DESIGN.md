# Reservation versus mandatory accounting reversal: transactional design (Q-R7)

Status: DESIGN ONLY (D-647). Owner basis: D-646 Q-R7 / Q-INV-006 ACCEPTED-CONDITIONAL: ordinary stock-reducing operations respect reservations; a MANDATORY accounting reversal needs an explicit, authorized, audited resolution of the conflicting reservations; no silent cancellation, no stock-integrity bypass, no widening of negative-stock exceptions; the exact transactional workflow is to be designed and independently reviewed. **Flagged for independent Opus accounting review before any implementation.** Nothing here modifies costing code (`InventoryCostingService`, protected-sensitive); the described code change is a proposal.

## 1. Problem
The posting guard (contract section 6 item 3) refuses any outflow that leaves `onhand_after < active reservations` (`stock_reserved`). A reversal of a receipt (`ReverseAsync`, outflow at `InventoryCostingService.cs:536`) or of an adjustment is mandatory accounting: it cannot be refused forever, yet it can leave reserved quantity uncovered.

## 2. Principles
1. Ordinary paths (issue, transfer-out, adjustment shortage, stocktake shortage, document reversal of an issue-type) keep the plain guard: refuse `stock_reserved`; the user releases first.
2. Only `ReverseAsync` of an INFLOW (a receipt-type reversal, the one outflow the user cannot avoid) may proceed past reservations, and only with an explicit, authorized resolution carried in the request. There is no ambient override, no permission that skips the guard, and no override for any other caller.
3. Resolution = explicit release of exactly the minimum set of conflicting reservations needed, recorded as part of the reversal, never a silent cancellation and never a partial cut of a reservation quantity (reservations are released whole; the user may re-create a smaller one afterwards).
4. R1 (sum active <= onhand) holds after commit in every case: the reversal and the releases commit together or not at all.
5. The negative-stock exception is NOT widened: the reversal may not create a negative obligation to make room, and an eligible item gets no new route; if after resolution `onhand_after < 0` the reversal fails as today (`insufficient_stock`).

## 3. Workflow
1. Preview (read-only, no lock held across calls): `GET reversal-conflicts` for the document returns `onhand_after`, the active reservations of each affected (item, warehouse) in the deterministic release order (oldest first, then id), and the exact set that must be released. The preview is advisory: it is recomputed under the lock.
2. Execute: the user holding BOTH the reversal permission of the document type AND the release permission on the warehouse (`company.reservations.release`), supplies `resolution: { reservationIds: [...], reason }`. A second person is NOT required by default (the release permission is the authorization); whether maker-checker applies is an owner question (recorded fail-closed: single actor, audited, reviewed in Opus review). If the actor lacks the release code on a conflicting warehouse the reversal is refused `stock_reserved`.
3. Inside ONE audited transaction, in this sequence: (a) take the position locks in the engine order (warehouse, then item) for every pair of the reversal; (b) read on-hand and the active sum after the lock; (c) if `onhand_after >= active` nothing to resolve, proceed; (d) else the supplied ids must be a subset of the active reservations of those pairs, and releasing them must restore `onhand_after >= active_remaining`; otherwise refuse `stock_reserved` with the still-missing quantity and change nothing; (e) release the reservations (`ReleaseIfActive`, reason "reversal conflict resolution <doc>"), one audit event each (new event `ReservationReleasedForReversal`, number allocated at implementation, carrying document id, reservation id, actor, reason); (f) append the reversal entries; (g) commit. Reservation rows touched are locked by id ascending AFTER the position locks (contract lock order); no reservation operation takes a position lock after a row lock.
4. A reservation released by resolution is reported to its creator through the existing notification path (Q-INV notifications honour permissions; no detail beyond what the recipient may see).

## 4. Required code change (DESCRIBED ONLY; protected-sensitive, comprehensive checks, Opus review)
In `InventoryCostingService.AppendEntryAsync` (line 255), beside the existing `qtyAfter` check: for `direction < 0` entries add `await ReservationGuard.EnsureCoveredAsync(cx, pos, qtyAfter, ct)` which reads `Σ active reservations` (the shared SQL expression `status='active' AND expires_at > transaction_timestamp()`) for the pair AFTER the existing position lock and throws `CostingException("stock_reserved")` when `qtyAfter < sum`. An opt-in `cx.ReservationResolution` (set only by `ReverseAsync` for an inflow reversal, and only from a request field populated by the reversal caller after step 3(d)) carries the ids already released in this transaction, so the guard then sees the reduced sum. Inflow entries never reach the guard. The guard is a no-op while no reservation table exists or the gate is OFF (inert until the migration is authorized). Also: `AppendEpochEntryAsync` (epoch or back-dated entries) goes through `AppendEntryAsync`, so it is guarded too; whether epoch replay should resolve or refuse is part of the review.

## 5. Failure and concurrency analysis
* Release racing the reversal: releases only lower the sum, the reversal re-reads under the lock: conservative.
* Creation racing the reversal: creation takes the same position lock; whichever second sees the other's effect.
* Resolution list stale (new reservation after the preview): step 3(d) refuses; the user re-previews.
* Idempotency: the reversal key replays the stored operation; the releases are part of that operation and are not repeated.
* Failure at any step rolls back releases, audit and entries together.

## 6. Open points for the independent Opus review (not decided here)
Maker-checker on resolution; whether the creator's consent matters; epoch replay behaviour; whether adjustment reversal (receipt-back and issue-back legs) counts as inflow reversal; a database backstop (Q-R8) if the review finds application enforcement insufficient.

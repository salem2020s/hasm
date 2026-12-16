# Part B (reduced MASTER-02 minimum) - LOCAL EVIDENCE

Owner approval of S1 (N-13 cleared). Unit tests only (no PostgreSQL class in scope). All components are unwired and unregistered; cross-module sources were read only, never edited.

## M2-RES-01 `Master2ReservationMinimumAdapter` - DONE
`IReservationMinimumSource` over `MinStockService.ListAsync` (through the `MinStockLister` delegate; `Over(companyId, service)` composes the real service). Company-bound; one (item, warehouse) lookup; the single requested warehouse is the whole visible set passed; configured minimum or `null` (never a fabricated zero); empty ids give null without any lookup; more than one row / a row of another pair / total > 1 throws `reservation_minimum_answer_ambiguous` (fail closed). No write.
## M2-RES-03 `Master2ReservationWarehouseGuard` - DONE
Lists ONE warehouse through `IReservationStore.ListAsync` (all pages, bounded 500 x 200), applies `ReservationWarehouseDeactivationCheck` at the injected `TimeProvider` instant; expired, released and consumed rows do not block; store failure, malformed page, unbounded listing or empty warehouse id refuse with `warehouse_reservation_check_unavailable` (no exception text); cancellation propagates; the fake store throws on every write path, none is called.
Tests `Master2ReservationAdaptersTests` (7). Mutants caught and reverted: empty answer -> 0m (fails the null test), failure -> allowed (fails the fail-closed test).
## M2-FXS-03 `Master2FxPeriodEndPreflight` - DONE
Per-position independent run over `MasterFxRemeasurementPreparation.PrepareForActorAsync` (actor authority required; un-actored overload not used). Refused/unsupported/failing positions never alter others; no netting and no total; `AlreadyApplied` run keys reported; typed `rounding_residual` separate from gain/loss with report-level `PostingRefusalCode = fx_residual_treatment_not_decided` (D-671); estimated rate, hyperinflation and other unsupported scopes refuse with stable codes; other company / other period end / duplicate run keys / null position / invalid key / more than 500 positions refuse individually. Inert value list: no journal, no write, no account mapping.
Tests `Master2FxPeriodEndPreflightTests` (7). Mutants caught and reverted: posting refusal removed, duplicate check disabled (2 tests failed).

## Validation
Full unit project after a clean rebuild: Total 7835, Passed 7835, Failed 0, Skipped 0 (= 7821 + 14 new).

## R-M2-02 wiring requests (Cloud)
1. SUPERSEDED (claude/m2-cloud-fixes): the 4.6 check now runs inside the deactivation transaction under the warehouse row lock (FOR SHARE on the reservation path); the separate pre-deactivation call below is redundant and must NOT be wired as the enforcement. Original text: Warehouse deactivation route (`WarehouseManagementService.DeactivateAsync`, see docs/evidence/lb-next-b2/n3b/REQUEST-warehouse-deactivation-wiring.md): call `Master2ReservationWarehouseGuard.CheckAsync(warehouseId)` before deactivating and refuse with `warehouse_has_active_reservations` / `warehouse_reservation_check_unavailable`; construct it with the company's `IReservationStore` and the system `TimeProvider`.
2. `MasterReservationReadModel`: register `Master2ReservationMinimumAdapter.Over(companyId, minStockService)` as the per-company `IReservationMinimumSource` (it is company-bound, so it must be created per company/request).
3. FX preflight is a pure component: Cloud supplies the `IFxClosingRateReadAuthority` adapter (N-8) and the position source (carrying base from the ledger, scope facts, applied run keys).
R-M2-03: no new PostgreSQL class in Part B, no registry change.

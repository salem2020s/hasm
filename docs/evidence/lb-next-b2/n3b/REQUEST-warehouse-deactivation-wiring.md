# REQUEST (Cloud): wire the reservation guard into warehouse deactivation

Source: contract 4.6 / Q-R5. The pure check is `ReservationWarehouseDeactivationCheck.Check(warehouseId, reservations, instant)` in `src/backend/Hasm.Infrastructure/Inventory/Reservations/ReservationWarehouseDeactivationCheck.cs`.

Call site (outside the allowed paths, Cloud edits): `WarehouseManagementService.DeactivateAsync` in `src/backend/Hasm.Infrastructure/CompanyConfiguration/WarehouseManagementService.cs` (line 42 at the reviewed head), inside the same company transaction before the status change. Read the holding rows through the shared active predicate of the reservation store (`SqlReservedStockReader.ActivePredicate`, instant = transaction_timestamp()), call `Check`, and on `Allowed == false` return the code `warehouse_has_active_reservations` (HoldingCount may be shown to the caller).

No wiring is done locally; the component is inert.

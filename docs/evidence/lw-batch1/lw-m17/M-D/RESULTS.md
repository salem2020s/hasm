# LW-M17 M-D (T-CDF-004): notification remainder

Done: `NegativeStockObligationAlertSource` (+ `INegativeObligationReader`, production reader over `NegativeStockManagementService.ListObligationsAsync`), inert, 4 unit tests (`Lw17/NegativeStockObligationAlertSourceTests`). Closes the "negative-stock exceptions not yet covered by an adapter" follow-up of `notification-center.md` line 33 as a source; registration in the inbox and the contract text are Cloud's (WIRING-REQUEST W-4).

Not done:
- Tracking reassignment source: the reassignment list is a status list without a decision-eligibility check (`TrackingReassignmentManagementService.ListAsync`); building an approval source would need that check, which is an existing service change (outside allowed paths).
- Cheque-alert follow-ups, settings: mute and seen already exist as preferences (`notificationsMute`, `notificationsSeen`); no new settings store without a migration.
- S8 part: waits for the owner's NC scope (`OWNER-2026-12-11-NOTIFICATION-CENTER` needs_review), recorded N-5.
- PostgreSQL class: none needed (source is a pure mapper over an existing service; its SQL is covered by the existing negative-stock tests).

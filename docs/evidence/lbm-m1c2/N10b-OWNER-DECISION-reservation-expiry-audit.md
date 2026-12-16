# OWNER DECISION REQUEST (N-10b / F10): does a reservation expiry need an audit event?

Status: OPEN, owner-reserved. Cloud does NOT decide. Nothing is implemented, registered or reserved by this document. Until the owner answers, expiry writes no audit (the current, approved behaviour).

## Facts (read from the repository)
* Approved 0078 contract (`CompanyDatabase/Migrations/0078_company_stock_reservations.sql`, header A1 and contract 4.3): expiry is DERIVED state; "no job is needed". Status `2 expired` is set only by OPTIONAL housekeeping at or after `expires_at`; the trigger refuses marking before expiry, refuses any move out of `expired`, and allows only released (1) or expired (2) as writes.
* Audit event numbers used by reservations: 1134 `Created`, 1135 `Released` (`ReservationAuditEvents`), 1136 `Requested`, 1137 `Approved` (`ReservationResolutionAuditEvents`). The inventory master-data range is 1120-1139, but 1139 is already the base of `StockEventKind` (`StockDocumentModel.cs`, `Base = 1139`), so the free numbers inside that range must be verified against the audit registry before any is named. This document names none.
* `ReservationService` (expiry scan, bounded by `ExpiryScanPages`) and `SqlReservationStore` (line ~247) write a plain transaction for the housekeeping mark; no audit row, because no number exists.
* Availability never depends on the mark: an expired reservation stops counting at `expires_at` through the shared SQL expression (transaction time), marked or not. So an audit event is evidence only, never a control.

## The question
When housekeeping marks a reservation expired, should a business audit event be written?

## Options
| | Option | Effect | Cost / risk |
|---|---|---|---|
| A | No event (CURRENT) | Expiry stays derived state. Evidence = the row (`status = 2`, `expires_at`) plus the Created event. | None. The mark time is not recorded (the row has no `marked_at`), so "when did housekeeping run" is not provable; "when did it expire" is (`expires_at`). |
| B | One event per marked reservation (new number, e.g. `Expired`) | Every housekeeping mark is audited with the reservation id and `expires_at`. | Needs a new audit event registration (protected registry), actor semantics (housekeeping has no user: a system actor must be defined), and write amplification (one audit row per expired reservation, in the same transaction as the mark). Changes the approved 0078 reading "no event for expiry" (contract 4.3), so it is a contract amendment, not an implementation detail. |
| C | One summary event per housekeeping pass (count and window) | Proves the pass ran without per-row rows. | Same registry and system-actor needs; weaker per-reservation evidence; summary event numbering and Detail format to be defined. |
| D | No event, but record the mark moment in the row (new column) | Evidence without the audit stream. | Needs a schema change (migration request, exact-hash authorization). Not recommended: the row is immutable except status. |

## Cloud recommendation (not a decision)
Option A (confirm "no event"). Reasons: expiry is not an act of a user, it is the passing of time; the approved contract chose derived state deliberately; availability does not depend on the mark; the Created event plus `expires_at` already prove the full lifecycle; B/C add a protected registry change and a system-actor concept for no control benefit. Revisit only if a regulator or the owner wants proof of housekeeping execution (then C, with a defined system actor).

## What the owner needs to answer
1. A, B, C or D. 2. If B or C: the event number (owner or lead allocates against the audit registry), the system-actor identity, and whether Detail carries `expires_at`. 3. If D: authorise a migration request.

## What changes after the answer
A: Local records "confirmed none" and closes N-10b/F10. B/C: Cloud registers the event number (protected registry), Local adds the write in `SqlReservationStore` housekeeping (same transaction as the mark) and tests; D: separate migration request.

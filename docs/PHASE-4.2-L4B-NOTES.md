# Phase 4.2 L4b/L4c: service layer (INERT, LW-M2, independent review pending)

Status 2026-12-13. Branch `local/LW-M2`. Design: `docs/PHASE-4.2-LICENSING-ARCHITECTURE.md` 7.1, 7.2, 7.6, 7.7; L4a notes `docs/PHASE-4.2-L4A-NOTES.md` (review L4, L6, L9); owner directive D-595 (option A). **INERT: nothing here is registered, constructed or called by any host, endpoint or existing service; no endpoint; no migration; activation stays blocked under D-569; no signing-key handling beyond the existing verification.**

## Layout (`src/backend/Hasm.Infrastructure/Licensing/Gate/`, namespace `Hasm.Infrastructure.Licensing.Gate`)
| File | Content |
|---|---|
| `CountedActionGate.cs` | `CountedAction` (closed set of the 7.6 call sites), `CountedActionCatalogue` (action to event kind, nature, licensed operation), `CountedActionFacts.Build` (server-side key and fact from persisted ids, coherence check), `ICountedActionGate`, `NoOpCountedActionGate` (default: allows, no fact, nothing counted), `LicenceCountedActionGate` (never wired: enforcement policy, then D-595 selection) |
| `OverLimitSelection.cs` | pure D-595 option A rules and the `IOverLimitSelectionSource` port |
| `TrialFloorReconciler.cs` | pure installation-wide floor and startup reconciliation, ports `ITrialLineageRegistry`, `ILocalTrialFloorStore`, `ICompanyTrialEvidenceSource`, `TrialStartupReconciler` (monotone raises only), `TrialUsageFactory` (companies counted as ever created) |
| `LicenceStatusProjection.cs` | pure body of `GET /api/v1/license/status` (`docs/api-contracts/licence-status.md`) |

## Rules as implemented
* Call site: one catalogued action per counted path; the key is derived from the PERSISTED document id and posting occurrence, never from input; a reversal action requires the persisted original (L6: a free-form adjustment linked to X is a counted action, not a reversal); a counted action cannot carry a link.
* Trial limit and read-only are decided by the existing `LicenceEnforcementPolicy` (unchanged); at the Trial limit counted actions are refused and linked reversals admitted.
* D-595 option A (licensed Full state only): over `maxCompanies` only the customer's selected companies are writable; over named seats only seated users write; an oversized or empty selection makes nothing writable (fail closed); reads are never decided here.
* Floors: the installation floor is the maximum of every registered lineage's high-water, the local file's floor and each company's own effective count; raises are monotone (company counters are raised by the counter inside its own transaction, never by the runner). Blocking findings (lineage missing, unregistered, mismatched, duplicated, chain invalid, negative values, unreadable ports) make the evidence inconsistent, so counted postings are refused at the Trial limit; a dropped company's lineage is informational and its floor persists; Trial companies count as EVER created. Clock rollback beyond 5 minutes is reported and the effective time never goes back.

## Not done / open
System tables and the local file format: `docs/evidence/lw-m2/phase-4.2/MIGRATION-REQUEST-1.md`. The existing architecture pins (`LicenceStateTests`, `EntitlementVerifierTests`) must list the new `Gate` folder: `docs/evidence/lw-m2/NEEDS.md`. Seat leases for concurrent sessions (7.2) and activation flows (L6) are out of scope.

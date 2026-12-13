# Contract: licence status (Phase 4.2 L4b, design 7.7), READ ONLY, PROPOSED, NOT WIRED

Status: **no endpoint exists.** The pure projection `Hasm.Infrastructure.Licensing.Gate.LicenceStatusProjection` fixes the body below; the endpoint slice (L6, `Hasm.Api/Licensing`) wires it. Activation of licensing stays blocked by D-569; until then the product does not enforce anything and a status route, if added, reports what the inert state service would say. Fail-closed: no state or no usage = read-only answer (reads stay allowed).

## `GET /api/v1/license/status`
Permission: any signed-in user (design 7.7). The administrator-only fields (masked licence id, activation id, installation key short form) are NOT part of this projection and are added by the endpoint slice with the masking rules of 4.1; a non-administrator never receives an identifier, key or token.

Response (JSON, camelCase of `LicenceStatusView`):
```
{ model: "trial"|"perpetual"|"subscription"|"unknown",
  state: "TrialActive"|"TrialLimitReached"|"UnlicensedOverLimit"|"PerpetualActive"|"PerpetualVersionNotEntitled"|"SubscriptionFull"|"SubscriptionReadOnly"|"unknown",
  capability: "TrialRules"|"Full"|"ReadOnly",
  stateReason: "<stable code, e.g. license_valid, trial_limit_reached, trial_counter_inconsistent, license_unlicensed_over_limit, license_state_unavailable>",
  readOnly: bool,            // true = licence read-only (writes refused except licence management); data stays readable, reportable, exportable, backupable
  postingAllowed: bool,      // false at the Trial limit, with inconsistent Trial evidence, or read-only (linked corrections stay allowed at the Trial limit; see 7.5)
  limits: { companies, users|null, branches|null, warehouses|null, trialTransactions|null, seatMode|null, seats|null },
  usage:  { companies, enabledUsers, branchesEverCreated, warehousesEverCreated, trialTransactions, trialEvidenceConsistent },
  features: [ "<code>" ],    // sorted
  notices: [ { code, params: { "<k>": "<v>" } } ] }
```
Rules the UI may rely on: `usage.companies` in the Trial counts companies EVER created (a second company ever created is `UnlicensedOverLimit`, read-only); `usage.trialTransactions` is the installation-wide effective count (maximum of every floor). A `null` limit is not limited by the licence.

Notice codes (stable; messages are bilingual keys in the UI): `trial_limit_reached`, `trial_counter_inconsistent`, `trial_evidence_inconsistent`, `trial_lineage_missing`, `trial_lineage_unregistered`, `trial_lineage_company_mismatch`, `trial_lineage_duplicate`, `trial_trial_chain_invalid`, `trial_trial_counter_negative`, `trial_clock_rollback_detected`, `trial_reconciliation_unavailable`, `companies_over_limit` (`limit`, `existing`), `seats_over_limit` (`limit`, `enabled`), `license_state_unavailable`.

## Over-limit licences (D-595, option A)
A valid licence with fewer allowed companies (or named seats) than exist is NOT read-only. `companies_over_limit` / `seats_over_limit` tell the customer to choose: the customer selects which companies stay writable within `maxCompanies` (and which enabled users hold the named seats). Everything else stays readable, reportable, exportable and backupable; nothing is deleted or hidden; perpetual rights are never disabled by time. A write in a non-selected company is refused `company_not_writable_over_limit` (HTTP 403 `{code}`), by a non-seated user `seat_not_assigned_over_limit`, with an invalid selection `over_limit_selection_invalid`. Until a selection exists no company is writable (fail closed; open question recorded in `docs/evidence/lw-m2/NEEDS.md`). The selection endpoints are NOT part of this contract (they need the system tables: migration request).

## Global refusal codes (design 7.7, unchanged) plus
`company_not_writable_over_limit`, `seat_not_assigned_over_limit`, `over_limit_selection_invalid`, `trial_limit_reached`, `license_read_only`, `module_not_licensed`, `seat_limit_reached`, `company_limit_reached`, `user_limit_reached`, `version_not_entitled` (HTTP 403 with `{code}`).

# DS-11 Licensing screens (status, activation, offline import, transfer, seats, banners)

Label: CONTRACT-DERIVED (`licence-status.md`; `docs/PHASE-4.2-LICENSING-ARCHITECTURE.md` section 7.7 and COORDINATION row UI-LIC-1), NEEDS FIDELITY REVIEW. Task: T-UI-007 (2 units) after T-LIC-003. Blocker D-569: nothing activates before the independent exact-head security re-review; the UI is built against mocks and stays gated. Server-side enforcement only: the UI never decides entitlement.

## 1. Screens
(a) **Licence status** (any signed-in user): model badge (trial/perpetual/subscription/unknown), state, capability (TrialRules/Full/ReadOnly), limits vs usage (companies, users, branches, warehouses, trial transactions, seats) as progress rows with text "n of m"; `null` limit = "not limited"; `stateReason` and `notices[]` (stable codes -> translated messages); administrator-only fields (masked licence id, activation id, installation key short form) appear only when the server returns them.
(b) **Activation** (`system.license.manage` + step-up): tabs "Online" (activation code `L` single field, format-validated shape only; Activate), "Offline" (Generate request file `HACTREQ1`, Import entitlement file `HLIC2/HSTS2`, shows verifier refusal codes e.g. `license_wrong_key_binding`). Step-up authentication dialog = existing MFA/step-up pattern.
(c) **Renewal/refresh** (Refresh button; `licensing_service_unreachable` leaves state unchanged and says so), **Transfer/release** (case id `M` required; release receipt file download; two-person/support policy text from server codes), **Seats** (named-seat list: user display name, client kind, since; Release action) and **over-limit selection** (D-595 option A: choose which companies stay writable within `maxCompanies` and which users hold named seats; codes `companies_over_limit`, `seats_over_limit`, `over_limit_selection_invalid`).
(d) **Global banners** (shared banner slot in the shell): Trial usage near limit, `license_read_only`, grace, `trial_counter_inconsistent`, verification notices; persistent, text + icon, link to (a). Posting disabled state shown in document screens by the existing server refusal codes (`trial_limit_reached`, `license_read_only`, `module_not_licensed`, `seat_limit_reached`, `company_limit_reached`, `user_limit_reached`, `version_not_entitled`, `company_not_writable_over_limit`, `seat_not_assigned_over_limit`) with HTTP 403 `{code}`.

## 2. Layout
Status screen `bounded`; usage rows as a compact two-column definition list; 960x600: banners compress to one line with "Details".

## 3. Acceptance
No licence logic in the client (a test greps no limit constants); every refusal code and notice code present in both catalogs; read-only licence leaves data readable/exportable (UI shows controls disabled with reason, never hides data); secrets (activation codes, keys) never logged, never in URLs, field `autocomplete=off`; both clients identical (adapter only for file pickers).
Traceability: SRS licensing/Trial (4.2), D-566, D-569, D-595, L4b contract.

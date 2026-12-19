# LW-M19 / LW-M20 error code registration request (Cloud owns `errorCodes.test.ts` and `messages.ts`)

The shared frontend test `errorCodes.test.ts` lists these service codes as untranslated. Local may not edit that test or messages.ts. Cloud should register an Arabic and English text for each (or confirm they never reach a user):

- Closing-rate confirmation: `as_of_in_future`, `as_of_required`, `body_required`, `closing_rate_already_confirmed`, `currency_is_base`, `estimate_note_required`, `estimate_note_too_long`, `estimated_rate_not_confirmable`, `independent_confirmation_required`, `rate_already_confirmed`, `rate_kind_not_closing`, `rate_not_confirmed`, `rate_not_found`, `source_label_required`, `source_label_too_long`, `source_reference_too_long`.
- Reservations: `insufficient_available_stock`, `item_not_reservable`, `reservation_not_found`, `reservations_not_enabled`, `tracking_reservation_not_supported`, `warehouse_not_active`, `expiry_invalid`, `reason_too_long`.

Pre-existing failures of the same test that are not Local's: `evidence_seal_mismatch`, `period_final_closed`, `reason_invalid`, `reopen_*`, `request_*`, `session_not_closed`, `seal_mismatch`, `final_closed_period`.

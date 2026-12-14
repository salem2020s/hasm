# LW-M14 ERRORCODES-REQUEST

Stable error-code strings used by the new routes. Most are the shared existing ones (`validation_failed`, `forbidden`, `not_found`, `export_too_large`, `unauthorized`); read the endpoint files for the exact list before adding to `errorCodes.test.ts`. New strings introduced by this package (search `Lw14Http.Bad` / `ConfigResult.Fail` literals in the new endpoint and service files):

- `partial_scope` (a NOTICE code in the tracking export document, not an HTTP error code; header `X-Hasm-Partial-Scope: true`)
- `concurrent_change` (tracking trace export when the trace total moved between pages)
- `print_document_not_final` is the EXISTING merged code (M-C reuses it).
- Surfaced unchanged from existing services: the tracking-disabled refusal of `TrackingBalanceManagementService`, the allocation refusal codes of `AllocationSuggester`/`AllocationService`.

If Cloud's code scan finds a string not in this list, it comes from an existing service and is already registered.

---

## CLOUD RECONCILIATION (Cloud integration, branch claude/lw-m14-integration; Local's text above is unchanged)

The list above is incomplete and partly wrong (review record H-1): `concurrent_change` already exists on main, and `partial_scope` is a report notice value. The failing `src/frontend/apps/web/src/errorCodes.test.ts` named these items, resolved in `messages.lwm14.ts` (merged in `messages.ts`) and `errorCodes.test.ts`:

* API codes translated (AR and EN, `error.*`): `invalid_doc_type`, `invalid_group_by`, `invalid_view`, `repeated`, `standard_template_not_found`.
* Service codes translated: `allocation_source_not_found`, `bank_account_not_found`, `invalid_family`, `representative_applies_to_sales_only`.
* AllocationReadEndpoints.cs references `AllocationService` (internal area `Receivables/`): the test's documented procedure was followed. `AllocationService` was removed from `INTERNAL_API_TRIPWIRE`, `AllocationService.cs` was excluded from the `Receivables/` entry of `INTERNAL_AREAS`, and every code it throws was translated (allocation_already_answered, allocation_approver_not_independent, allocation_currency_mismatch, allocation_direction_mismatch, allocation_document_not_found, allocation_document_type_not_a_source, allocation_document_type_not_a_target, allocation_document_type_not_classified, allocation_not_found, allocation_party_mismatch, allocation_request_not_found, allocation_unallocation_exceeds_remaining, allocation_unallocation_request_not_found, allocation_voucher_party_missing, currency_unknown) and removed from the internal and not-a-client-code lists.
* Reviewed reasons (`NOT_A_CLIENT_CODE`, not client refusals): report notice codes `facts_only`, `item_group_live`, `matches_not_listed`, `partial_scope`; parameter-kind tokens `bank_account`, `item_group`; print field keys `book_quantity`, `counted_quantity`; document type identifiers `purchase_order`, `purchase_return`, `sales_invoice`, `sales_return`, `supplier_invoice`.

import { describe, expect, it } from "vitest";
import { catalog } from "./messages";

/**
 * Phase 3.8C S4b wiring (contract docs/api-contracts/tracking-reassignment.md): every stable refusal code of the tracking reassignment API has a
 * translation in BOTH languages as an ERROR key (a `.field.*` key does not count: the top-level 409/400 `error` has no field; P-STOCK review Low) (the generic ones are shared catalog entries, the specific ones live in messages.stock.ts).
 */
const CODES = [
  "reassignment_not_found", "reassignment_tracking_not_active", "reassignment_item_not_lot_tracked", "reassignment_item_serial_not_supported", "reassignment_same_lot",
  "self_approval_not_allowed", "invalid_status", "revision_conflict", "precondition_required", "lot_not_found", "lot_quantity_insufficient", "lot_expired", "warehouse_inactive", "branch_inactive", "invalid_if_match", "validation_failed",
];

describe("tracking reassignment error codes", () => {
  for (const lang of ["ar", "en"] as const) {
    it(`every refusal code of the contract is translated (${lang})`, () => {
      const keys = new Set(Object.keys(catalog[lang]));
      const missing = CODES.filter((c) => !Object.keys(catalog[lang]).some((k) => k.endsWith(`.error.${c}`)) && !keys.has(`error.${c}`));
      expect(missing).toEqual([]);
    });
  }
});

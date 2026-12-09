import { describe, expect, it } from "vitest";
import { countInputs, countRow } from "./pages/StocktakeTrackingEditor";

describe("Stocktake tracking count DTO", () => {
  it("preserves registered lot identity and does not restate registered dates", () => {
    const row = countRow(1, { rowNo: 1, lotId: "lot-id", lotCode: "A", serialId: null, serial: null, manufacturingDate: "2026-01-01", expiryDate: "2027-01-01", countedQuantity: 0, bookQuantity: 5, variance: -5, registered: true });
    expect(countInputs([row], "lot", true)).toEqual([{ lotId: "lot-id", countedQuantity: 0 }]);
  });
  it("supports new expiry-only counts by their date code", () => {
    expect(countInputs([{ ...countRow(1), expiry: "2027-01-01", quantity: "2.5" }], "expiry", true)).toEqual([{ lotCode: "2027-01-01", expiryDate: "2027-01-01", countedQuantity: 2.5 }]);
  });
  it("allows missing serials (zero) and preserves leading zeroes", () => {
    expect(countInputs([{ ...countRow(1), code: "0001", quantity: "0" }], "serial", false)).toEqual([{ serial: "0001", countedQuantity: 0 }]);
  });
  it("rejects incomplete or invalid counts without guessing", () => {
    for (const quantity of ["", "-1", "2", "0.5"]) {
      expect(countInputs([{ ...countRow(1), code: "0001", quantity }], "serial", false)).toBeNull();
    }
    expect(countInputs([{ ...countRow(1), quantity: "1" }], "lot", false)).toBeNull();
  });
  it("keeps new lot dates separate and permits a zero count", () => {
    expect(countInputs([{ ...countRow(1), code: "L1", quantity: "0", manufacture: "2026-01-01" }], "lot", false)).toEqual([{ lotCode: "L1", countedQuantity: 0, manufacturingDate: "2026-01-01" }]);
  });
});

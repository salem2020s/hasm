import { I18nProvider } from "@hasm/ui";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { catalog } from "./messages";
import { describe, expect, it } from "vitest";
import { countInputs, countRow, StocktakeTrackingEditor, type CountRow } from "./pages/StocktakeTrackingEditor";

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

describe("Stocktake tracking editor controls", () => {
  const registered = () => countRow(1, { rowNo: 1, lotId: "lot-id", lotCode: "A", serialId: null, serial: null, manufacturingDate: "2026-01-01", expiryDate: "2027-01-01", countedQuantity: 2, bookQuantity: 5, variance: -3, registered: true });
  function Editor() {
    const [rows, setRows] = useState<CountRow[]>([registered()]);
    return <StocktakeTrackingEditor kind="lot" hasExpiry rows={rows} onChange={setRows} readOnly={false} />;
  }
  it("keeps registered identity and dates immutable while allowing a count correction", async () => {
    render(<I18nProvider catalog={catalog}><Editor /></I18nProvider>);
    const user = userEvent.setup();
    const editor = within(screen.getByTestId("stocktake-tracking-editor"));
    expect(editor.getByDisplayValue("A")).toHaveAttribute("readonly");
    expect(editor.getByDisplayValue("2027-01-01")).toHaveAttribute("readonly");
    expect(editor.getByDisplayValue("2026-01-01")).toHaveAttribute("readonly");
    const count = editor.getByLabelText(catalog.ar["stk.counted_base"]!);
    await user.clear(count);
    await user.type(count, "0");
    expect(count).toHaveValue("0");
    expect(editor.queryByText("5")).toBeNull();
    expect(editor.queryByText("-3")).toBeNull();
  });
  it("disables all fields and hides mutation controls for read-only details", () => {
    render(<I18nProvider catalog={catalog}><StocktakeTrackingEditor kind="lot" hasExpiry rows={[registered()]} onChange={() => {}} readOnly /></I18nProvider>);
    const editor = within(screen.getByTestId("stocktake-tracking-editor"));
    expect(editor.getByDisplayValue("A")).toBeDisabled();
    expect(editor.getByLabelText(catalog.ar["stk.counted_base"]!)).toBeDisabled();
    expect(editor.queryByRole("button")).toBeNull();
  });
});

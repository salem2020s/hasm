import { I18nProvider } from "@hasm/ui";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import { catalog } from "./messages";
import { StockTrackingEditor, trackingEditorInputs, trackingEditorRow, type TrackingEditorRow } from "./pages/StockTrackingEditor";

describe("Stock tracking editor DTO boundary", () => {
  it("preserves lot identity, quantity and receipt dates", () => {
    const row = trackingEditorRow(1, { lotCode: "LOT-001", baseQuantity: 2.5, expiryDate: "2027-01-01", manufacturingDate: "2026-01-01" });
    expect(trackingEditorInputs([row], "lot", true, true)).toEqual([{ lotCode: "LOT-001", baseQuantity: 2.5, expiryDate: "2027-01-01", manufacturingDate: "2026-01-01" }]);
    expect(trackingEditorInputs([row], "lot", false, true)).toEqual([{ lotCode: "LOT-001", baseQuantity: 2.5 }]);
  });
  it("names expiry-only batches by date without inventing a lot code", () => {
    const row = { ...trackingEditorRow(1), expiryDate: "2027-01-01", quantity: "٢٫٥" };
    expect(trackingEditorInputs([row], "expiry", false, true)).toEqual([{ expiryDate: "2027-01-01", baseQuantity: 2.5 }]);
  });
  it("preserves serial identifiers verbatim without sending quantities or issue dates", () => {
    const row = { ...trackingEditorRow(1), serial: "000123", expiryDate: "2027-01-01", quantity: "42" };
    expect(trackingEditorInputs([row], "serial", false, true)).toEqual([{ serial: "000123" }]);
    expect(trackingEditorInputs([row], "serial", true, true)).toEqual([{ serial: "000123", expiryDate: "2027-01-01" }]);
  });
  it("refuses ambiguous numeric text without rounding or auto-allocation", () => {
    const row = { ...trackingEditorRow(1), lotCode: "L1", quantity: "1,000" };
    expect(trackingEditorInputs([row], "lot", true, false)).toBeNull();
    expect(trackingEditorInputs([], "lot", true, false)).toEqual([]);
  });
  it("preserves Persian decimal input and rejects blank or non-decimal quantities", () => {
    const row = { ...trackingEditorRow(1), lotCode: "L1", quantity: "۱۲٫۵" };
    expect(trackingEditorInputs([row], "lot", false, false)).toEqual([{ lotCode: "L1", baseQuantity: 12.5 }]);
    for (const quantity of ["", " ", "1e3", "0x10", "Infinity", "٥٬٠٠٠"]) {
      expect(trackingEditorInputs([{ ...row, quantity }], "lot", false, false)).toBeNull();
    }
  });
  it("rejects missing tracking identifiers without synthesizing them", () => {
    const row = { ...trackingEditorRow(1), quantity: "2" };
    expect(trackingEditorInputs([row], "lot", false, false)).toBeNull();
    expect(trackingEditorInputs([row], "serial", false, false)).toBeNull();
    expect(trackingEditorInputs([row], "expiry", false, true)).toBeNull();
  });
  it("leaves duplicate serial validation to the server", () => {
    const rows = [trackingEditorRow(1, { serial: "A" }), trackingEditorRow(2, { serial: "A" })];
    expect(trackingEditorInputs(rows, "serial", false, false)).toEqual([{ serial: "A" }, { serial: "A" }]);
  });
});

describe("Stock tracking editor controls", () => {
  function SerialEditor() {
    const [rows, setRows] = useState<TrackingEditorRow[]>([]);
    return <StockTrackingEditor kind="serial" receipt={false} hasExpiry={false} rows={rows} onChange={setRows} />;
  }
  it("accepts pasted serials as text and permits removal in Arabic", async () => {
    render(<I18nProvider catalog={catalog}><SerialEditor /></I18nProvider>);
    const user = userEvent.setup();
    const paste = screen.getByLabelText(catalog.ar["stock.tracking_editor.paste"]!);
    await user.click(paste);
    await user.paste("00001\n00002");
    await user.click(screen.getByRole("button", { name: catalog.ar["stock.tracking_editor.paste_add"]! }));
    expect(screen.getAllByTestId("stock-tracking-row")).toHaveLength(2);
    expect(screen.getByDisplayValue("00001")).toBeInTheDocument();
    expect(screen.getByDisplayValue("00002")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: catalog.ar["stock.tracking_editor.remove"] + " 1" }));
    expect(screen.queryByDisplayValue("00001")).toBeNull();
  });
  it("makes existing detail rows read-only when requested", () => {
    render(<I18nProvider catalog={catalog}><StockTrackingEditor kind="serial" receipt={false} hasExpiry={false} rows={[trackingEditorRow(1, { serial: "123" })]} onChange={() => {}} readOnly /></I18nProvider>);
    expect(screen.getByDisplayValue("123")).toBeDisabled();
    expect(screen.queryByRole("button", { name: catalog.ar["stock.tracking_editor.add"]! })).toBeNull();
  });
});

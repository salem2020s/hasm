import { describe, expect, it } from "vitest";
import { inboxDestination, linkedDocument } from "./routes";

const id = "3b22b282-b0bc-43c5-abd8-c610176b325f";

describe("notification routing", () => {
  it.each([
    ["journal", "/accounting/journal"],
    ["commercial", "/commercial/documents"],
    ["stock_document", "/inventory/stock-documents"],
    ["stocktake", "/inventory/stocktakes"],
    ["cash_voucher", "/accounting/cash-vouchers"],
    ["cash_transfer", "/accounting/cash-transfers"],
    ["import", "/company/imports"],
  ] as const)("opens %s through its source route", (source, base) => {
    const path = `${base}/${id}`;
    expect(inboxDestination(source, path, id)).toBe(path);
    expect(linkedDocument(path)).toEqual({ source, base, id });
    expect(inboxDestination(source, `${base}/${id}/extra`, id)).toBeNull();
    expect(linkedDocument(`${base}/%2E%2E`)).toBeNull();
  });

  it("maps the cheque alert's exact list link and a valid cheque ID to the protected detail route", () => {
    const base = "/accounting/cheques";
    expect(inboxDestination("cheque_due", "/cheques", id)).toBe(`${base}/${id}`);
    expect(linkedDocument(`${base}/${id}`)).toEqual({ source: "cheque_due", base, id });
    expect(inboxDestination("cheque_due", "//example.test/cheques", id)).toBeNull();
    expect(inboxDestination("cheque_due", "/cheques", "../" + id)).toBeNull();
    expect(inboxDestination("cheque_due", "/cheques")).toBeNull();
    expect(linkedDocument(`${base}/${id}/extra`)).toBeNull();
  });

  it("only opens allowlisted list routes for list sources", () => {
    expect(inboxDestination("retention_policy", "/company/attachment-retention", id)).toBe("/company/attachment-retention");
    expect(inboxDestination("low_stock", "/inventory/stock-balances")).toBe("/inventory/stock-balances");
    expect(inboxDestination("flow_mode", "https://example.test/company/flow-mode")).toBeNull();
    expect(inboxDestination("low_stock", "//example.test/inventory/stock-balances")).toBeNull();
    expect(inboxDestination("journal", "/company/imports/" + id, id)).toBeNull();
  });
});

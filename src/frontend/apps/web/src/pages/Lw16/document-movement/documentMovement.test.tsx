import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { movementAr, movementEn } from "../../../messages.lwb1.movement";
import { apiError, fakeTransport, renderLw16, sameKeys } from "../kit/testKit";
import { DocumentMovementPage, toDisplayRows, type MovementResponse } from "./DocumentMovementPage";

const totals = [{ docType: "sales_invoice", currency: "USD", documents: 2, lines: 3, quantity: "7", mixedUnits: true, net: "100", tax: "16", gross: "116" }];
const detail: MovementResponse = {
  family: "sales", docType: null, from: "2026-01-01", to: "2026-01-31", periodBasis: "document_date", groupBy: "none", view: "detail", complete: false, unverifiedDocumentIds: ["d9"], includedDocuments: 2, itemGroupClassification: "live",
  total: 1, offset: 0, limit: 200, groups: null, subtotals: null, totals,
  rows: [{ documentId: "d1", docType: "sales_invoice", officialNumber: "INV-1", documentDate: "2026-01-05", branchId: "b1", partyId: "p1", currency: "USD", lineNo: 1, itemId: "i1", unitId: "u1", itemGroupId: null, warehouseId: null, quantity: "3", net: "50", tax: "8", gross: "58" }],
};
const summary: MovementResponse = {
  ...detail, groupBy: "party", view: "summary", complete: true, rows: null, subtotals: null,
  groups: [{ docType: "sales_invoice", currency: "USD", key: "party-77", documents: 2, lines: 3, quantity: "7", mixedUnits: true, net: "100", tax: "16", gross: "116" }],
};

const byLbl = (text: string) => screen.getByLabelText((c, el) => el?.tagName !== "FORM" && el?.tagName !== "SECTION" && (c === text || c === `${text} *`));

describe("LW-M16 document movement report", () => {
  it("maps detail rows and group rows without inventing values", () => {
    expect(toDisplayRows(detail)[0]).toMatchObject({ officialNumber: "INV-1", lineNo: 1, key: null, documents: null, net: "50" });
    expect(toDisplayRows(summary)[0]).toMatchObject({ key: "party-77", documents: 2, officialNumber: null, documentDate: null, mixedUnits: true });
  });

  it("does not request until the required family and dates are given, then sends them and the defaults, and flags an incomplete result", async () => {
    const transport = fakeTransport(() => detail);
    renderLw16(<DocumentMovementPage transport={transport} />);
    expect(transport.getJson).not.toHaveBeenCalled();
    await userEvent.selectOptions(byLbl(movementEn["lwb1.mov.family"]), "sales");
    await userEvent.type(byLbl("From date"), "2026-01-01");
    await userEvent.type(byLbl("To date"), "2026-01-31");
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    expect(await screen.findByText("INV-1")).toBeInTheDocument();
    const url = transport.getJson.mock.calls[0][0] as string;
    expect(url).toContain("/api/v1/company/document-reports/movement?");
    expect(url).toContain("family=sales");
    expect(url).toContain("from=2026-01-01");
    expect(url).toContain("to=2026-01-31");
    expect(url).toContain("groupBy=none");
    expect(url).toContain("view=detail");
    expect(screen.getByText(movementEn["lwb1.mov.incomplete"])).toBeInTheDocument();
    expect(screen.getByText(movementEn["lwb1.mov.itemGroupLive"])).toBeInTheDocument();
    expect(screen.getByText("116")).toBeInTheDocument();   // the totals table is the server's, not recomputed
  });

  it("a caller with no grant for the family gets the forbidden state and no data", async () => {
    const transport = fakeTransport(() => apiError(403, "forbidden"));
    renderLw16(<DocumentMovementPage transport={transport} />);
    await userEvent.selectOptions(byLbl(movementEn["lwb1.mov.family"]), "purchase");
    await userEvent.type(byLbl("From date"), "2026-01-01");
    await userEvent.type(byLbl("To date"), "2026-01-31");
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    expect(await screen.findByTestId("document-movement-forbidden")).toBeInTheDocument();
    expect(screen.queryByText("INV-1")).toBeNull();
  });

  it("Arabic RTL and catalog parity", () => {
    const transport = fakeTransport(() => summary);
    renderLw16(<DocumentMovementPage transport={transport} />, "ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getAllByText(movementAr["lwb1.mov.title"]).length).toBeGreaterThan(0);
    expect(sameKeys(movementAr, movementEn)).toEqual({ onlyAr: [], onlyEn: [] });
  });
});

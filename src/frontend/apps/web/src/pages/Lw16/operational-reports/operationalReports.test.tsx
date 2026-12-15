import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { opAr, opEn } from "../../../messages.lwb1.operational";
import { apiError, fakeTransport, renderLw16, sameKeys } from "../kit/testKit";
import { OperationalReportsPage } from "./OperationalReportsPage";

const byLbl = (text: string) => screen.getByLabelText((c, el) => el?.tagName !== "FORM" && el?.tagName !== "SECTION" && (c === text || c === `${text} *`));
const dim = { dimension: "branch", from: "2026-01-01", to: "2026-01-31", baseCurrency: "USD", totals: { opening: "0.0000", debit: "150.0000", credit: "150.0000", closing: "0.0000" }, rows: [{ id: "b1", code: "BR1", nameAr: "الفرع الأول", nameEn: "First branch", opening: "0.0000", debit: "150.0000", credit: "150.0000", closing: "0.0000" }] };
const tax = { from: "2026-01-01", to: "2026-01-31", includedDocuments: 3, excludedDocumentIds: ["bad-doc-1"], rows: [{ docType: "sales_invoice", currency: "USD", taxId: "t1", taxCode: "VAT15", treatment: "standard", ratePercent: "15.0000", documents: 3, base: "100.0000", amount: "15.0000" }], totals: [{ docType: "sales_invoice", currency: "USD", documents: 3, net: "100.0000", tax: "15.0000", gross: "115.0000" }] };

async function fill() {
  await userEvent.type(byLbl("From date"), "2026-01-01");
  await userEvent.type(byLbl("To date"), "2026-01-31");
  await userEvent.click(screen.getByRole("button", { name: "Run report" }));
}

describe("LW-M16 operational reports", () => {
  it("branch summary: exact strings, localized name, route and range", async () => {
    const transport = fakeTransport(() => dim);
    renderLw16(<OperationalReportsPage transport={transport} />, "en");
    await fill();
    expect(await screen.findByText("First branch")).toBeInTheDocument();
    expect(screen.getAllByText("150.0000").length).toBeGreaterThan(0);
    expect(transport.getJson.mock.calls[0][0]).toContain("/api/v1/company/reports/branch-summary?from=2026-01-01&to=2026-01-31");
  });

  it("shows the Arabic name in Arabic", async () => {
    renderLw16(<OperationalReportsPage transport={fakeTransport(() => dim)} />, "ar");
    await userEvent.type(byLbl("من تاريخ"), "2026-01-01");
    await userEvent.type(byLbl("إلى تاريخ"), "2026-01-31");
    await userEvent.click(screen.getByRole("button", { name: "عرض التقرير" }));
    expect(await screen.findByText("الفرع الأول")).toBeInTheDocument();
    expect(document.documentElement.dir).toBe("rtl");
  });

  it("tax report lists excluded snapshot ids and says they were not summed", async () => {
    const transport = fakeTransport(() => tax);
    renderLw16(<OperationalReportsPage transport={transport} />);
    await userEvent.click(screen.getByRole("tab", { name: opEn["lwb1.op.tax"] }));
    await fill();
    expect(await screen.findByText("bad-doc-1")).toBeInTheDocument();
    expect(screen.getByText(opEn["lwb1.op.excluded"])).toBeInTheDocument();
    expect(transport.getJson.mock.calls[0][0]).toContain("/reports/tax-report?");
  });

  it("a viewer refused with 403 sees no rows", async () => {
    renderLw16(<OperationalReportsPage transport={fakeTransport(() => apiError(403, "forbidden"))} />);
    await fill();
    expect(await screen.findByTestId("branch-summary-forbidden")).toBeInTheDocument();
  });

  it("catalog parity", () => { expect(sameKeys(opAr, opEn)).toEqual({ onlyAr: [], onlyEn: [] }); });
});

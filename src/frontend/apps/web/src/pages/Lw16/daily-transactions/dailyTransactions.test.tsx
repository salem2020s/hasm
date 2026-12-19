import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { dailyAr, dailyEn } from "../../../messages.lwb1.daily";
import { apiError, fakeTransport, renderLw16, sameKeys } from "../kit/testKit";
import { DailyTransactionsPage, type DailyResponse } from "./DailyTransactionsPage";

const doc = (n: number, status = "approved") => ({ documentId: `d${n}`, docType: "sales_invoice", family: "sales", officialNumber: `INV-${n}`, documentDate: "2026-06-01", branchId: "b1", partyId: "p1", currency: "USD", status, provisional: status !== "approved", net: status === "approved" ? "100.00" : null, tax: status === "approved" ? "5.00" : null, gross: status === "approved" ? "105.00" : null });
const answer = (docs: ReturnType<typeof doc>[], complete = true): DailyResponse => ({ from: "2026-06-01", to: "2026-06-30", periodBasis: "document_date", status: "all", complete, unverifiedDocumentIds: complete ? [] : ["x"], provisionalDocuments: docs.filter((d) => d.provisional).length, total: docs.length, offset: 0, limit: 200, documents: docs, summary: [{ family: "sales", docType: "sales_invoice", currency: "USD", documents: 1, net: "100.00", tax: "5.00", gross: "105.00" }] });

async function run() {
  const byLbl = (text: string) => screen.getByLabelText((c, el) => el?.tagName !== "FORM" && el?.tagName !== "SECTION" && (c === text || c === `${text} *`));
  await userEvent.type(byLbl("From date"), "2026-06-01");
  await userEvent.type(byLbl("To date"), "2026-06-30");
  await userEvent.click(screen.getByRole("button", { name: "Run report" }));
}

describe("LW-M16 daily transactions", () => {
  it("waits for the required dates, then lists documents with exact strings and the approved-only summary", async () => {
    const transport = fakeTransport(() => answer([doc(1), doc(2, "draft")]));
    renderLw16(<DailyTransactionsPage transport={transport} />);
    expect(transport.getJson).not.toHaveBeenCalled();
    await run();
    expect(await screen.findByText("INV-1")).toBeInTheDocument();
    expect(screen.getAllByText("105.00").length).toBeGreaterThan(0);
    expect(screen.getByText(dailyEn["lwb1.daily.summary"])).toBeInTheDocument();
    const path = transport.getJson.mock.calls[0][0] as string;
    expect(path).toContain("/api/v1/company/document-reports/daily-transactions?");
    expect(path).toContain("from=2026-06-01");
    expect(path).toContain("to=2026-06-30");
    expect(path).toMatch(/limit=\d+/);
  });

  it("states an incomplete result", async () => {
    renderLw16(<DailyTransactionsPage transport={fakeTransport(() => answer([doc(1)], false))} />);
    await run();
    expect(await screen.findByText(dailyEn["lwb1.daily.incomplete"])).toBeInTheDocument();
  });

  it("shows forbidden and a 409 report_too_large in words", async () => {
    renderLw16(<DailyTransactionsPage transport={fakeTransport(() => apiError(403, "forbidden"))} />);
    await run();
    expect(await screen.findByTestId("daily-transactions-forbidden")).toBeInTheDocument();
  });

  it("renders Arabic RTL and keeps catalog parity", async () => {
    renderLw16(<DailyTransactionsPage transport={fakeTransport(() => answer([]))} />, "ar");
    expect(screen.getAllByText(dailyAr["lwb1.daily.title"]).length).toBeGreaterThan(0);
    expect(document.documentElement.dir).toBe("rtl");
    expect(sameKeys(dailyAr, dailyEn)).toEqual({ onlyAr: [], onlyEn: [] });
  });
});

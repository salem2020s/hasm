import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { trkAr, trkEn } from "../../../messages.lwb1.tracking";
import { apiError, fakeLookup, fakeTransport, pickEntity, renderLw16, sameKeys } from "../kit/testKit";
import { TrackingReportsPage } from "./TrackingReportsPage";

const row = { kind: "lot", itemId: "i1", itemCode: "ITM-1", warehouseId: "w1", warehouseCode: "WH-A", lotCode: "L-77", serial: null, quantity: "12.500", manufacturedOn: null, expiresOn: "2026-07-01", registeredExpiresOn: "2026-06-01", expiryCorrected: true, state: "expiring_soon", daysToExpiry: 12 };
const balances = { report: "balances", total: 1, skip: 0, take: 50, expiringSoonDays: 30, operativeDate: "2026-06-19", partialScope: false, items: [row] };
const byLbl = (text: string) => screen.getByLabelText((c, el) => el?.tagName !== "FORM" && el?.tagName !== "SECTION" && (c === text || c === `${text} *`));

describe("LW-M16 tracking reports", () => {
  it("lists balances with exact quantity, the corrected expiry and the skip/take paging", async () => {
    const transport = fakeTransport(() => balances);
    renderLw16(<TrackingReportsPage transport={transport} />);
    expect(await screen.findByText("12.500")).toBeInTheDocument();
    expect(screen.getByText(/2026-07-01 \(corrected\)/)).toBeInTheDocument();
    const path = transport.getJson.mock.calls[0][0] as string;
    expect(path).toContain("/api/v1/company/stock-tracking/reports/balances?");
    expect(path).toContain("skip=0");
    expect(path).toMatch(/take=\d+/);
  });

  it("the expiry register tab reads its own route", async () => {
    const transport = fakeTransport(() => ({ ...balances, report: "expiry_register" }));
    renderLw16(<TrackingReportsPage transport={transport} />);
    await screen.findByText("12.500");
    await userEvent.click(screen.getByRole("tab", { name: trkEn["lwb1.trk.expiry"] }));
    await screen.findByText("12.500");
    expect(transport.getJson.mock.calls.at(-1)![0]).toContain("/reports/expiry-register?");
  });

  it("a partial export scope is stated", async () => {
    renderLw16(<TrackingReportsPage transport={fakeTransport(() => ({ ...balances, partialScope: true }))} />);
    expect(await screen.findByText(trkEn["lwb1.trk.partial"])).toBeInTheDocument();
  });

  it("the trace needs kind and item and sends the lot code", async () => {
    const transport = fakeTransport((p) => p.includes("/trace") ? { total: 1, skip: 0, take: 50, partialScope: false, subject: { kind: "lot", id: "x", itemId: "i1", itemCode: "ITM-1", lotCode: "L-77", serial: null, expiresOn: null, registeredExpiresOn: null, expiryCorrected: false, inStock: true, warehouseId: null, warehouseCode: null }, items: [{ entryId: "e1", sourceKind: "grn", sourceId: "s1", sourceNumber: "GRN-5", docType: "goods_receipt", lineNo: 1, warehouseId: "w1", warehouseCode: "WH-A", direction: "in", quantity: "3.000", effectiveDate: "2026-05-01", recordedAtUtc: "2026-05-01T08:00:00Z", isReversal: false, sourceReversed: false }] } : balances);
    transport.lookup = fakeLookup({ item: [{ id: "i1", label: "Item one" }] });
    renderLw16(<TrackingReportsPage transport={transport} />);
    await screen.findByText("12.500");
    await userEvent.click(screen.getByRole("tab", { name: trkEn["lwb1.trk.trace"] }));
    await userEvent.selectOptions(byLbl(trkEn["lwb1.trk.kind"]), "lot");
    await pickEntity(trkEn["lwb1.trk.itemId"], "Item one");
    await userEvent.type(byLbl(trkEn["lwb1.trk.lotCode"]), "L-77");
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    expect(await screen.findByText("GRN-5")).toBeInTheDocument();
    const path = transport.getJson.mock.calls.at(-1)![0] as string;
    expect(path).toContain("kind=lot");
    expect(path).toContain("lotCode=L-77");
    expect(path).toContain("itemId=i1");
  });

  it("forbidden shows no rows; Arabic RTL; catalog parity", async () => {
    renderLw16(<TrackingReportsPage transport={fakeTransport(() => apiError(403, "forbidden"))} />);
    expect(await screen.findByTestId("tracking-balances-forbidden")).toBeInTheDocument();
    expect(screen.queryByText("ITM-1")).toBeNull();
    expect(sameKeys(trkAr, trkEn)).toEqual({ onlyAr: [], onlyEn: [] });
  });

  it("renders Arabic RTL", () => {
    renderLw16(<TrackingReportsPage transport={fakeTransport(() => balances)} />, "ar");
    expect(document.documentElement.dir).toBe("rtl");
    expect(screen.getAllByText(trkAr["lwb1.trk.balances"]).length).toBeGreaterThan(0);
  });
});

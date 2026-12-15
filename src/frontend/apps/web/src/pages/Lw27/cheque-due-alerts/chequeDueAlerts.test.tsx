import { screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { alertAr, alertEn } from "../../../messages.lwb1.alerts";
import { apiError, fakeTransport, renderLw16, sameKeys } from "../../Lw16/kit/testKit";
import { ChequeDueAlertsPage, type AlertsResponse } from "./ChequeDueAlertsPage";

const item = (n: number, status = "dueSoon") => ({ source: "cheque_due", key: `k${n}`, link: "/cheques", fields: { chequeId: `c${n}`, status, daysToDue: status === "overdue" ? "-3" : "4", direction: "Incoming", state: "Portfolio", branchId: "b1", bankName: "Bank A", chequeNumber: `CHQ-${n}`, partyId: null, currency: "USD", amount: "1500.00", dueDate: "2026-12-20" } });
const body = (items: ReturnType<typeof item>[], extra: Partial<AlertsResponse> = {}): AlertsResponse => ({ items, total: items.length, offset: 0, limit: 50, digest: "d".repeat(32), unavailable: [], truncated: [], ...extra });

describe("LW-M27 cheque due alerts", () => {
  it("reads only the cheque_due alerts and lists overdue and due-soon cheques with exact amounts", async () => {
    const transport = fakeTransport(() => body([item(1, "overdue"), item(2)]));
    renderLw16(<ChequeDueAlertsPage transport={transport} />);
    expect(await screen.findByText("CHQ-1")).toBeInTheDocument();
    expect(screen.getByText("Overdue")).toBeInTheDocument();
    expect(screen.getByText("Due soon")).toBeInTheDocument();
    expect(screen.getAllByText("1500.00 USD").length).toBe(2);
    const path = transport.getJson.mock.calls[0][0] as string;
    expect(path).toContain("/api/v1/company/inbox/alerts?");
    expect(path).toContain("source=cheque_due");
    expect(screen.queryByRole("button", { name: /approve|reject|decide|delete/i })).toBeNull();
  });

  it("an empty answer shows the empty state, not a zero invented count", async () => {
    renderLw16(<ChequeDueAlertsPage transport={fakeTransport(() => body([]))} />);
    expect(await screen.findByText("No matching results.")).toBeInTheDocument();
  });

  it("states a truncated source and an unavailable source", async () => {
    renderLw16(<ChequeDueAlertsPage transport={fakeTransport(() => body([item(1)], { truncated: ["cheque_due"], unavailable: ["low_stock"] }))} />);
    expect(await screen.findByText(alertEn["lwb1.alert.truncated"])).toBeInTheDocument();
    expect(screen.getByText(alertEn["lwb1.alert.unavailable"])).toBeInTheDocument();
  });

  it("without permission nothing is requested or shown", async () => {
    const transport = fakeTransport(() => body([item(1)]));
    renderLw16(<ChequeDueAlertsPage transport={transport} can={() => false} />);
    expect(await screen.findByTestId("cheque-due-alerts-forbidden")).toBeInTheDocument();
    expect(transport.getJson).not.toHaveBeenCalled();
    expect(screen.queryByText("CHQ-1")).toBeNull();
  });

  it("a 403 from the server shows no data", async () => {
    renderLw16(<ChequeDueAlertsPage transport={fakeTransport(() => apiError(403, "forbidden"))} />);
    expect(await screen.findByTestId("cheque-due-alerts-forbidden")).toBeInTheDocument();
  });

  it("Arabic RTL and catalog parity", async () => {
    renderLw16(<ChequeDueAlertsPage transport={fakeTransport(() => body([item(1, "overdue")]))} />, "ar");
    expect(await screen.findByText(alertAr["lwb1.alert.status.overdue"])).toBeInTheDocument();
    expect(document.documentElement.dir).toBe("rtl");
    expect(sameKeys(alertAr, alertEn)).toEqual({ onlyAr: [], onlyEn: [] });
  });
});

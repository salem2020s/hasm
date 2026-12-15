import { act, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import { dailyAr, dailyEn } from "../../../messages.lwb1.daily";
import { commonAr, commonEn } from "../../../messages.lwb1.common";
import { reportsEn } from "../../../messages.lwb1.reports";
import { DailyTransactionsPage, dailySpec } from "../daily-transactions/DailyTransactionsPage";
import { ReportScreen } from "./ReportScreen";
import { StockValuationExportPage } from "../export-reports/ExportReportPages";
import { ReceivablesStatementPage } from "../receivables-statement/ReceivablesStatementPage";
import { apiError, fakeLookup, fakeTransport, fakeTransportWithLookup, pickEntity, renderLw16, type FakeTransport } from "./testKit";
import { MAX_ENTITY_OPTIONS, MAX_ENTITY_SELECTED, type EntityLookup, type ReportTransport } from "./reportSpec";

/** LW-V3 I04: entity filters are chosen through the injected scoped lookup, never typed; no raw ids are shown; nothing is requested or exported more broadly than what was chosen. */
const emptyDaily = { from: "2026-06-01", to: "2026-06-30", periodBasis: "document_date", status: "all", complete: true, unverifiedDocumentIds: [], provisionalDocuments: 0, total: 0, offset: 0, limit: 200, documents: [], summary: [] };
const GUID_P = "11111111-aaaa-bbbb-cccc-000000000001";
const GUID_W1 = "22222222-aaaa-bbbb-cccc-000000000001";
const GUID_W2 = "22222222-aaaa-bbbb-cccc-000000000002";

const byLbl = (text: string) => screen.getByLabelText((c, el) => el?.tagName !== "FORM" && el?.tagName !== "SECTION" && (c === text || c === `${text} *`));
async function runDaily() {
  await userEvent.type(byLbl("From date"), "2026-06-01");
  await userEvent.type(byLbl("To date"), "2026-06-30");
  await userEvent.click(screen.getByRole("button", { name: "Run report" }));
}
const lastPath = (t: FakeTransport) => t.getJson.mock.calls.at(-1)![0] as string;

describe("LW-V3 entity pickers in the report kit", () => {
  it("chooses by label, sends the id on the wire and never shows the raw id", async () => {
    const transport = fakeTransportWithLookup(() => emptyDaily, fakeLookup({ party: [{ id: GUID_P, label: "Customer One" }] }));
    renderLw16(<DailyTransactionsPage transport={transport} />);
    await pickEntity(dailyEn["lwb1.daily.partyId"], "Customer One");
    expect(screen.queryByText(GUID_P)).toBeNull();
    await runDaily();
    await waitFor(() => expect(transport.getJson).toHaveBeenCalled());
    expect(lastPath(transport)).toContain(`partyId=${GUID_P}`);
    expect(screen.getByRole("combobox", { name: dailyEn["lwb1.daily.partyId"] })).toHaveDisplayValue("Customer One");
    expect(document.body.textContent).not.toContain(GUID_P);
  });

  it("repeatable filter keeps one query key per chosen id, lists chosen labels and removes by keyboard", async () => {
    const transport = fakeTransportWithLookup(() => emptyDaily, fakeLookup({ warehouse: [{ id: GUID_W1, label: "Main warehouse" }, { id: GUID_W2, label: "Cold store" }] }));
    renderLw16(<DailyTransactionsPage transport={transport} />);
    await pickEntity(dailyEn["lwb1.daily.warehouseId"], "Main warehouse");
    await pickEntity(dailyEn["lwb1.daily.warehouseId"], "Cold store");
    expect(screen.getByText("Main warehouse", { selector: "bdi" })).toBeInTheDocument();
    await runDaily();
    await waitFor(() => expect(transport.getJson).toHaveBeenCalled());
    expect(lastPath(transport)).toContain(`warehouseId=${GUID_W1}&warehouseId=${GUID_W2}`);
    const remove = screen.getByRole("button", { name: commonEn["lwb1.entity.remove"].replace("{label}", "Main warehouse") });
    remove.focus();
    await userEvent.keyboard("{Enter}");
    expect(screen.queryByText("Main warehouse", { selector: "bdi" })).toBeNull();
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    await waitFor(() => expect(lastPath(transport)).toContain(`warehouseId=${GUID_W2}`));
    expect(lastPath(transport)).not.toContain(GUID_W1);
  });

  it("an absent lookup shows a localized unavailable note, offers no raw-id input and does not broaden the request", async () => {
    const transport = fakeTransport(() => emptyDaily);
    renderLw16(<DailyTransactionsPage transport={transport} />);
    expect(screen.getAllByText(commonEn["lwb1.entity.unavailable"]).length).toBeGreaterThan(0);
    expect(screen.queryByRole("textbox", { name: dailyEn["lwb1.daily.partyId"] })).toBeNull();
    await runDaily();
    await waitFor(() => expect(transport.getJson).toHaveBeenCalled());
    expect(lastPath(transport)).not.toContain("partyId");
  });

  it("a required entity filter without a lookup cannot run: nothing is requested", async () => {
    const transport = fakeTransport(() => ({}));
    renderLw16(<ReceivablesStatementPage transport={transport} />);
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    expect(transport.getJson).not.toHaveBeenCalled();
    expect(screen.getAllByText(commonEn["lwb1.entity.unavailable"]).length).toBeGreaterThan(0);
  });

  it("a 403 from the lookup shows a localized refusal and no options", async () => {
    const lookup: EntityLookup = { search: async () => { throw apiError(403, "forbidden"); } };
    renderLw16(<DailyTransactionsPage transport={fakeTransportWithLookup(() => emptyDaily, lookup)} />);
    expect((await screen.findAllByText(commonEn["lwb1.entity.denied"])).length).toBeGreaterThan(0);
    expect(screen.queryByRole("combobox", { name: dailyEn["lwb1.daily.partyId"] })).toBeNull();
  });

  it("a late provider answer fills the options afterwards and an unknown label stays safe", async () => {
    let release!: (v: { items: { id: string; label: string }[] }) => void;
    const lookup: EntityLookup = { search: () => new Promise((r) => { release = r; }) };
    renderLw16(<DailyTransactionsPage transport={fakeTransportWithLookup(() => emptyDaily, lookup)} />);
    expect(screen.queryByRole("option", { name: "Late customer" })).toBeNull();
    await waitFor(() => expect(release).toBeTypeOf("function"));   // the picker asks on a zero-delay timer
    await act(async () => { release({ items: [{ id: GUID_P, label: "Late customer" }] }); });
    expect(await screen.findAllByRole("option", { name: "Late customer" })).not.toHaveLength(0);
    expect(screen.queryByText(/Showing \d+ of \d+/)).toBeNull();   // no counts are disclosed
  });

  it("a deep-linked id without a resolvable label shows the safe localized text, never the id", async () => {
    const transport = fakeTransport(() => emptyDaily);
    renderLw16(<ReportScreen spec={dailySpec} transport={transport} initial={{ partyId: GUID_P }} />);
    expect(screen.getByText(commonEn["lwb1.entity.unresolved"])).toBeInTheDocument();
    expect(document.body.textContent).not.toContain(GUID_P);
  });

  it("a scope change drops chosen ids and labels and requests nothing until the user runs again", async () => {
    const lookupA = fakeLookup({ party: [{ id: GUID_P, label: "Customer One" }] });
    const lookupB = fakeLookup({ party: [{ id: "other", label: "Other customer" }] });
    const transports: Record<string, FakeTransport> = { A: fakeTransportWithLookup(() => emptyDaily, lookupA, "A"), B: fakeTransportWithLookup(() => emptyDaily, lookupB, "B") };
    function Host() {
      const [scope, setScope] = useState("A");
      return <><button type="button" onClick={() => setScope("B")}>switch</button><DailyTransactionsPage transport={transports[scope] as ReportTransport} /></>;
    }
    renderLw16(<Host />);
    await pickEntity(dailyEn["lwb1.daily.partyId"], "Customer One");
    await userEvent.click(screen.getByRole("button", { name: "switch" }));
    expect(await screen.findByTestId("daily-transactions-scope-reset")).toBeInTheDocument();
    expect(screen.queryByRole("option", { name: "Customer One" })).toBeNull();
    expect(screen.getByRole("combobox", { name: dailyEn["lwb1.daily.partyId"] })).toHaveDisplayValue(commonEn["lwb1.all"]);
    expect(transports.B.getJson).not.toHaveBeenCalled();
  });

  it("an export carries exactly the chosen ids and nothing broader", async () => {
    const transport = fakeTransportWithLookup(() => ({}), fakeLookup({ item: [{ id: "i1", label: "Item one" }] }));
    renderLw16(<StockValuationExportPage transport={transport} />);
    await userEvent.click(screen.getByTestId("stock-valuation-export-export-xlsx"));
    await waitFor(() => expect(transport.download).toHaveBeenCalledTimes(1));
    expect(transport.download.mock.calls[0][0]).not.toContain("itemId");
    await pickEntity(reportsEn["lwb1.sv.itemId"], "Item one");
    await userEvent.click(screen.getByTestId("stock-valuation-export-export-csv"));
    await waitFor(() => expect(transport.download).toHaveBeenCalledTimes(2));
    expect(transport.download.mock.calls[1][0]).toContain("itemId=i1");
  });

  it("renders at most MAX_ENTITY_OPTIONS unique options from an oversized lookup answer", async () => {
    const many = Array.from({ length: 120 }, (_, i) => ({ id: `w-${i}`, label: `Whs ${String(i).padStart(3, "0")}` }));
    const lookup: EntityLookup = { search: async () => ({ items: [...many, many[0]] }) };   // oversized and with a duplicate id
    renderLw16(<DailyTransactionsPage transport={fakeTransportWithLookup(() => emptyDaily, lookup)} />);
    await waitFor(() => expect(screen.queryAllByRole("option", { name: /Whs 000/ }).length).toBeGreaterThan(0));
    const shown = within(screen.getByTestId("daily-transactions-warehouseId-picker")).queryAllByRole("option", { name: /^Whs \d{3}$/ });
    expect(shown.length).toBe(MAX_ENTITY_OPTIONS);   // 120 offered + 1 duplicate id -> exactly the bound, each unique
    expect(new Set(shown.map((o) => o.textContent)).size).toBe(shown.length);
    expect(screen.queryByRole("option", { name: "Whs 119" })).toBeNull();
  });

  it("a repeatable filter stops accepting ids at MAX_ENTITY_SELECTED", async () => {
    const preset = Array.from({ length: MAX_ENTITY_SELECTED }, (_, i) => `w-${i}`).join(",");   // already at the bound (deep link)
    const transport = fakeTransportWithLookup(() => emptyDaily, fakeLookup({ warehouse: [{ id: "w-extra", label: "Extra warehouse" }] }));
    renderLw16(<ReportScreen spec={dailySpec} transport={transport} initial={{ warehouseId: preset, from: "2026-06-01", to: "2026-06-30" }} />);
    const chosen = () => within(screen.getByTestId("daily-transactions-warehouseId-chosen")).getAllByRole("button");
    expect(chosen().length).toBe(MAX_ENTITY_SELECTED);
    await pickEntity(dailyEn["lwb1.daily.warehouseId"], "Extra warehouse");   // the 51st id is refused
    expect(chosen().length).toBe(MAX_ENTITY_SELECTED);
    await userEvent.click(screen.getByRole("button", { name: "Run report" }));
    await waitFor(() => expect(transport.getJson).toHaveBeenCalled());
    expect(lastPath(transport)).not.toContain("w-extra");
    expect(lastPath(transport).split("warehouseId=").length - 1).toBe(MAX_ENTITY_SELECTED);
  });

  it("renders Arabic labels and keeps the new catalog keys in parity", async () => {
    const transport = fakeTransportWithLookup(() => emptyDaily, fakeLookup({ party: [{ id: GUID_P, label: "العميل الأول" }] }));
    renderLw16(<DailyTransactionsPage transport={transport} />, "ar");
    await pickEntity(dailyAr["lwb1.daily.partyId"], "العميل الأول");
    expect(document.documentElement.dir).toBe("rtl");
    for (const k of Object.keys(commonEn).filter((x) => x.startsWith("lwb1.entity."))) expect(commonAr[k]).toBeTruthy();
    for (const k of Object.keys(commonAr).filter((x) => x.startsWith("lwb1.entity."))) expect(commonEn[k]).toBeTruthy();
  });
});

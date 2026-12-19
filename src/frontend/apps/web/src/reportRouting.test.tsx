import type { ReportDefinitionInfo } from "@hasm/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

/** QA-036 (Preview 17, P1): every Report Center card must open the exact screen AND tab of its report; a screen's default tab may never replace the report that was asked for. */
const A = (k: string) => catalog.ar[k]!;
const go = async (hash: string) => {
  await screen.findByTestId("company-name");
  window.location.hash = hash;
  fireEvent(window, new HashChangeEvent("hashchange"));
};
beforeEach(() => { localStorage.clear(); window.location.hash = ""; });
const def = (id: string): ReportDefinitionInfo => ({ id, titleAr: id, titleEn: id, canExport: true, formats: ["csv"], supportsComparison: false, supportsGrouping: false, parameters: [], columns: [] });
const perms = [...ALL_PERMISSIONS, "company.ledgerreports.view", "company.financialstatements.view"];
const MAPPING: [string, string][] = [
  ["trial-balance", "#/accounting/reports?tab=tb"], ["general-ledger", "#/accounting/reports?tab=gl"],
  ["profit-and-loss", "#/accounting/statements?kind=profit-and-loss"], ["balance-sheet", "#/accounting/statements?kind=balance-sheet"], ["trading-account", "#/accounting/statements?kind=trading-account"],
];

describe("report center routing (QA-036)", () => {
  it.each(MAPPING)("the %s card opens %s", async (id, hash) => {
    renderApp(signedIn({ getReportDefinitions: vi.fn().mockResolvedValue({ reports: MAPPING.map(([i]) => def(i)) }) }, perms));
    await go("#/accounting/report-center");
    await userEvent.click(within(await screen.findByTestId(`rc-${id}`)).getByRole("button", { name: A("rc.open") }));
    expect(window.location.hash).toBe(hash);
  });
});

describe("a direct URL selects the requested tab (QA-036)", () => {
  const client = () => signedIn({ getReportDefinitions: vi.fn().mockResolvedValue({ reports: [] }) }, perms);
  it.each([["balance-sheet"], ["trading-account"], ["profit-and-loss"]])("statements ?kind=%s", async (kind) => {
    renderApp(client());
    await go(`#/accounting/statements?kind=${kind}`);
    const tab = await screen.findByRole("tab", { name: A(`st.tab.${kind}`) });
    await waitFor(() => expect(tab).toHaveAttribute("aria-selected", "true"));
  });
  it.each([["tb", "rep.trial_balance"], ["gl", "rep.general_ledger"]])("ledger reports ?tab=%s", async (tab, key) => {
    renderApp(client());
    await go(`#/accounting/reports?tab=${tab}`);
    const el = await screen.findByRole("tab", { name: A(key) });
    await waitFor(() => expect(el).toHaveAttribute("aria-selected", "true"));
  });
  it("an unknown value falls back to the default tab without an error", async () => {
    renderApp(client());
    await go("#/accounting/statements?kind=nonsense");
    const tab = await screen.findByRole("tab", { name: A("st.tab.profit-and-loss") });
    expect(tab).toHaveAttribute("aria-selected", "true");
  });
});

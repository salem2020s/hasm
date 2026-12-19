import { WorkspaceLayoutProvider, I18nProvider, createMemoryPreferenceStore, PREFERENCE_KEYS } from "@hasm/ui";
import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";
import { catalog } from "./messages";
import { currentFiscalPeriod, READINESS_MIN_INTERVAL_MS } from "./statusBar/StatusBar";
import { notifyNetworkError } from "./statusBar/networkSignal";
import { ALL_PERMISSIONS, signedIn } from "./test-utils";

const year = { id: "y1", name: "FY2026", startDate: "2026-01-01", endDate: "2026-12-31", periodType: "monthly", timeZone: "UTC", closed: false, closedAtUtc: null, revision: 1, createdAtUtc: "", periods: [
  { id: "p10", yearId: "y1", number: 10, startDate: "2026-10-01", endDate: "2026-10-31", status: "open", statusChangedAtUtc: null, revision: 1 },
  { id: "p11", yearId: "y1", number: 11, startDate: "2026-11-01", endDate: "2026-11-30", status: "open", statusChangedAtUtc: null, revision: 1 },
] };
const fiscalResp = (today: string | null) => ({ years: [year], today, closeChecksImplemented: false, can: {} });

let prefs = createMemoryPreferenceStore();
const WITH_FISCAL = [...ALL_PERMISSIONS, "company.fiscalyears.view"];
const client = (over: Record<string, unknown> = {}, perms: string[] = WITH_FISCAL) =>
  signedIn({ selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }), listFiscalYears: vi.fn().mockResolvedValue(fiscalResp("2026-11-09")), getCurrencies: vi.fn().mockResolvedValue({ currencies: [{ code: "JOD", nameEn: "Jordanian Dinar", minorUnits: 3, isBase: true, enabled: true, revision: 1 }], baseCurrency: "JOD", baseCurrencySelected: true, baseCurrencyLock: { locked: false, checksImplemented: false, unimplementedDomains: [] } }), ...over }, perms);
async function enter(c = client()) {
  window.location.hash = "#/";
  render(<I18nProvider catalog={catalog}><WorkspaceLayoutProvider preferences={prefs}><App client={c} /></WorkspaceLayoutProvider></I18nProvider>);
  await screen.findByTestId("view-menu-button");
  return c;
}
const choose = async (id: string) => { await userEvent.click(screen.getByTestId("view-menu-button")); await userEvent.click(await screen.findByTestId(`view-menu-${id}`)); };

beforeEach(() => { prefs = createMemoryPreferenceStore(); localStorage.clear(); });
afterEach(() => { vi.useRealTimers(); });

describe("Status bar (W2-S1)", () => {
  it("is hidden by default and makes no readiness request; the View entry is an unchecked checkbox", async () => {
    const c = await enter();
    expect(screen.queryByTestId("workspace-status")).toBeNull();
    expect(c.getReadiness).not.toHaveBeenCalled();
    await userEvent.click(screen.getByTestId("view-menu-button"));
    const entry = screen.getByTestId("view-menu-status");
    expect(entry).toHaveAttribute("role", "menuitemcheckbox");
    expect(entry).toHaveAttribute("aria-checked", "false");
  });

  it("shows readiness, company, base currency, edition, fiscal period and version (Arabic) with role=status", async () => {
    const c = await enter();
    await choose("status");
    const bar = await screen.findByTestId("workspace-status");
    expect(within(bar).getByRole("status")).toBeInTheDocument();
    await waitFor(() => expect(screen.getByTestId("status-connection")).toHaveTextContent("متصل"));
    expect(screen.getByTestId("status-company")).toHaveTextContent("شركة الأمل");
    await waitFor(() => expect(screen.getByTestId("status-currency")).toBeInTheDocument());
    expect(screen.getByTestId("status-edition")).toHaveTextContent("تجريبية");
    await waitFor(() => expect(screen.getByTestId("status-period")).toHaveTextContent("FY2026"));
    expect(screen.getByTestId("status-period")).toHaveTextContent("2026-11-01");
    expect(screen.getByTestId("status-version")).toHaveTextContent("1");
    expect(c.getReadiness).toHaveBeenCalledTimes(1);
    expect(document.documentElement.dir).toBe("rtl");
  });

  it("QA-011: shows the server's version, build id and channel when it reports them, and says unavailable when it cannot be read", async () => {
    await enter(client({ getHealth: vi.fn().mockResolvedValue({ status: "healthy", service: "hasm-api", version: "17.0.0", buildId: "abc123", channel: "preview" }) }));
    await choose("status");
    await waitFor(() => expect(screen.getByTestId("status-version")).toHaveTextContent("17.0.0"));
    expect(screen.getByTestId("status-version")).toHaveTextContent("abc123");
    expect(screen.getByTestId("status-version")).toHaveTextContent("preview");
  });

  it("QA-011: a failed version read shows the neutral unavailable text, never a default number", async () => {
    await enter(client({ getHealth: vi.fn().mockRejectedValue(new Error("offline")) }));
    await choose("status");
    await waitFor(() => expect(screen.getByTestId("status-version")).toHaveTextContent("غير متاح"));
    expect(screen.getByTestId("status-version")).not.toHaveTextContent("1.0.0");
  });

  it("omits what the user may not read, and never requests it", async () => {
    const perms = WITH_FISCAL.filter((p) => !["company.currencies.view", "company.settings.view", "company.fiscalyears.view"].includes(p));
    const c = await enter(client({}, perms));
    await choose("status");
    await screen.findByTestId("status-connection");
    await waitFor(() => expect(screen.getByTestId("status-version")).toBeInTheDocument());
    for (const id of ["currency", "edition", "period"]) expect(screen.queryByTestId(`status-${id}`)).toBeNull();
    expect(c.getCurrencies).not.toHaveBeenCalled();
    expect(c.getEntitlements).not.toHaveBeenCalled();
    expect(c.listFiscalYears).not.toHaveBeenCalled();
  });

  it("omits the fiscal period when the server has no business date or no matching period", async () => {
    await enter(client({ listFiscalYears: vi.fn().mockResolvedValue(fiscalResp(null)) }));
    await choose("status");
    await screen.findByTestId("status-connection");
    await waitFor(() => expect(screen.getByTestId("status-version")).toBeInTheDocument());
    expect(screen.queryByTestId("status-period")).toBeNull();
    expect(currentFiscalPeriod([year as never], "2027-02-01")).toBeNull();
    expect(currentFiscalPeriod([year as never], "2026-10-31")?.period.number).toBe(10);
  });

  it("shows a neutral state when the server answers with something other than 503", async () => {
    await enter(client({ getReadiness: vi.fn().mockResolvedValue("answered") }));
    await choose("status");
    await waitFor(() => expect(screen.getByTestId("status-connection")).toHaveTextContent("الخادم يردّ لكنه غير جاهز"));
  });

  it("reports an unreachable server and a not-ready service", async () => {
    await enter(client({ getReadiness: vi.fn().mockResolvedValue("database_unavailable") }));
    await choose("status");
    await waitFor(() => expect(screen.getByTestId("status-connection")).toHaveTextContent("الخدمة غير جاهزة"));
  });

  it("persists visibility through the preference store, and Focus Mode hides it without changing the flag", async () => {
    await enter();
    await choose("status");
    await screen.findByTestId("workspace-status");
    expect((prefs.get(PREFERENCE_KEYS.workspaceLayout) as { status: { visible: boolean } }).status.visible).toBe(true);
    await choose("focus");
    expect(screen.queryByTestId("workspace-status")).toBeNull();
    expect((prefs.get(PREFERENCE_KEYS.workspaceLayout) as { status: { visible: boolean } }).status.visible).toBe(true);
    await choose("focus");
    expect(await screen.findByTestId("workspace-status")).toBeInTheDocument();
  });

  it("English renders LTR labels", async () => {
    await enter();
    await userEvent.click(screen.getByRole("button", { name: /English|EN/ }));
    await choose("status");
    await waitFor(() => expect(screen.getByTestId("status-connection")).toHaveTextContent("Connected"));
    expect(document.documentElement.dir).toBe("ltr");
    expect(screen.getByTestId("status-company")).toHaveTextContent("Current company");
  });
});

describe("Status bar readiness: no continuous polling (A9)", () => {
  it("checks on start, on focus/visibility after 60 s, after a network error after 60 s, never on a timer", async () => {
    // fake timers BEFORE the bar is shown: a timer-driven poll started at mount would be caught by getTimerCount and the elapsed-time check below
    vi.useFakeTimers({ toFake: ["Date", "setInterval", "clearInterval", "setTimeout", "clearTimeout"], shouldAdvanceTime: true });
    const c = await enter();
    const intervalsBefore = vi.getTimerCount();   // after the shell is up: the Notification Center owns its own 60 s visible-only poll (NC-S5), which is not the status bar
    await choose("status");
    await waitFor(() => expect(c.getReadiness).toHaveBeenCalledTimes(1));
    expect(vi.getTimerCount()).toBe(intervalsBefore); // the bar added no interval
    const calls = () => (c.getReadiness as ReturnType<typeof vi.fn>).mock.calls.length;
    // time passing alone never triggers a request
    await act(async () => { vi.setSystemTime(Date.now() + 10 * READINESS_MIN_INTERVAL_MS); await vi.advanceTimersByTimeAsync(10 * READINESS_MIN_INTERVAL_MS); });
    expect(calls()).toBe(1);
    // focus after the minimum interval triggers one check; a second focus right after is throttled
    await act(async () => { window.dispatchEvent(new Event("focus")); });
    expect(calls()).toBe(2);
    await act(async () => { window.dispatchEvent(new Event("focus")); document.dispatchEvent(new Event("visibilitychange")); });
    expect(calls()).toBe(2);
    // network error: the same 60 s floor
    await act(async () => { notifyNetworkError(); });
    expect(calls()).toBe(2);
    await act(async () => { vi.setSystemTime(Date.now() + READINESS_MIN_INTERVAL_MS + 1); notifyNetworkError(); });
    expect(calls()).toBe(3);
    await act(async () => { notifyNetworkError(); });
    expect(calls()).toBe(3);
    // visibility change while hidden does nothing; once visible after the interval it checks
    await act(async () => { vi.setSystemTime(Date.now() + READINESS_MIN_INTERVAL_MS + 1); Object.defineProperty(document, "visibilityState", { value: "hidden", configurable: true }); document.dispatchEvent(new Event("visibilitychange")); });
    expect(calls()).toBe(3);
    await act(async () => { Object.defineProperty(document, "visibilityState", { value: "visible", configurable: true }); document.dispatchEvent(new Event("visibilitychange")); });
    expect(calls()).toBe(4);
  });

  it("stops listening once the bar is hidden", async () => {
    const c = await enter();
    await choose("status");
    await waitFor(() => expect(c.getReadiness).toHaveBeenCalledTimes(1));
    await choose("status");
    expect(screen.queryByTestId("workspace-status")).toBeNull();
    await act(async () => { window.dispatchEvent(new Event("focus")); notifyNetworkError(); });
    expect(c.getReadiness).toHaveBeenCalledTimes(1);
  });
});

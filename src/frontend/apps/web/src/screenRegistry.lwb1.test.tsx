import { screen, fireEvent, waitFor, cleanup } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { createCommandRegistry, FILE_COMMANDS, PILOT_COMMANDS, SCREEN_COMMANDS } from "./commands";
import { catalog } from "./messages";
import { REGISTERED_SCREENS, registeredCommands, registeredLauncherMap, registeredMenuItems, registeredRoutes, screenAllowed, validateScreens, type MenuGroup } from "./screenRegistry";
import { stockValuationProbe } from "./pages/Lw16/export-reports/ExportReportPages";
import { ROUTES } from "./App";
import { renderApp, signedIn } from "./test-utils";

/**
 * Q-L34 / CLEARANCE-C1 section 7: the 18 delivered Lw16/Lw26/Lw27 routes are registered in the exact order of section 3, with the real shell catalogue (no test-only copy),
 * each reachable only for a holder of its access rule, appearing in the four existing menu groups, as 18 Go commands and as the five server-discovered launchers.
 */
const PATHS = [
  "/accounting/operational-reports", "/accounting/receivables-statement", "/accounting/receivables-ageing", "/accounting/cheque-report", "/accounting/cheque-due-alerts", "/accounting/aggregation",
  "/accounting/bank-reconciliation-report", "/commercial/reconciliation", "/commercial/daily-transactions", "/commercial/document-movement", "/commercial/document-flow", "/inventory/stock-valuation",
  "/inventory/tracking-reports", "/company/numbering-register", "/accounting/bank-statement-import", "/commercial/recurring-runs", "/company/print-templates", "/company/print-standard-templates",
];
const codesOf = (a: { permission?: string; anyOf?: readonly string[]; anyScope?: string }) => [a.permission, ...(a.anyOf ?? []), a.anyScope].filter((x): x is string => !!x);
const ALL_CODES = [...new Set(REGISTERED_SCREENS.flatMap((s) => codesOf(s.access)))];
const probe = (perms: string[]) => ({ can: (p: string) => perms.includes(p), canAny: (p: string) => perms.includes(p), user: { isIdentityAdministrator: false } });
const items = (auth: ReturnType<typeof probe>, g: MenuGroup) => registeredMenuItems(g, auth, (k) => catalog.en[k] ?? k);

describe("C1 registration of the delivered report screens", () => {
  it("registers exactly the 18 routes of section 3 in order, with ascending unique commandOrder 1001..1018 and the real catalogue", () => {
    expect(REGISTERED_SCREENS.map((s) => s.path)).toEqual(PATHS);
    expect(REGISTERED_SCREENS.map((s) => s.commandOrder)).toEqual(Array.from({ length: 18 }, (_, i) => 1001 + i));
    const existing = new Set(ROUTES.filter((r) => !REGISTERED_SCREENS.some((x) => x.path === r.path)).map((r) => r.path));
    expect(() => validateScreens(REGISTERED_SCREENS, existing, catalog)).not.toThrow();
    for (const s of REGISTERED_SCREENS) for (const lang of ["ar", "en"] as const) expect(catalog[lang][s.labelKey]?.trim(), `${lang} ${s.labelKey}`).toBeTruthy();
    expect(ROUTES.filter((r) => PATHS.includes(r.path)).length).toBe(18);                      // they really are in the shell route table, once each
  });

  it("uses exactly one access rule per route and the stated width policy (only the import form is bounded)", () => {
    for (const s of REGISTERED_SCREENS) {
      expect(Object.keys(s.access).length, s.path).toBe(1);
      expect(s.width, s.path).toBe(s.path === "/accounting/bank-statement-import" ? undefined : "operational");
    }
    const r = registeredRoutes().find((x) => x.path === "/inventory/stock-valuation")!;
    expect(r.anyScope).toBe("company.stockbalance.export");                                   // the stricter code (both codes are enforced by the page probe and the server)
  });

  it("shows the sidebar items only to a holder: 8 accounting, 5 commercial, 2 inventory, 3 company for a user with every code, none for a user with none", () => {
    const all = probe(ALL_CODES);
    expect([items(all, "accounting").length, items(all, "commercial").length, items(all, "inventory").length, items(all, "company").length]).toEqual([8, 5, 2, 3]);
    const none = probe([]);
    for (const g of ["accounting", "commercial", "inventory", "company"] as MenuGroup[]) expect(items(none, g)).toEqual([]);
    const cheques = probe(["company.cheques.view"]);
    expect(items(cheques, "accounting").map((i) => i.id)).toEqual(["/accounting/cheque-report", "/accounting/cheque-due-alerts"]);
  });

  it("allows each route for a holder of its rule and refuses a user without it", () => {
    for (const s of REGISTERED_SCREENS) {
      expect(screenAllowed(s.access, probe(codesOf(s.access))), s.path).toBe(true);
      expect(screenAllowed(s.access, probe(ALL_CODES.filter((c) => !codesOf(s.access).includes(c)))), s.path).toBe(false);
    }
  });

  it("derives 18 go.* navigate commands that register through the real command registry", () => {
    const commands = registeredCommands();
    expect(commands.length).toBe(18);
    const registry = createCommandRegistry([...PILOT_COMMANDS, ...FILE_COMMANDS, ...SCREEN_COMMANDS, ...commands], catalog);
    for (const s of REGISTERED_SCREENS) expect(registry.get(`go.${s.path.slice(1).replace(/\//g, "-")}`)?.effect).toEqual({ type: "navigate", path: s.path });
  });

  it("lists exactly the server-discovered report ids as Report Center launchers", () => {
    expect(registeredLauncherMap()).toEqual({
      "receivables-statement": "/accounting/receivables-statement", "receivables-ageing": "/accounting/receivables-ageing", "cheque-register": "/accounting/cheque-report",
      "aggregation-trial-balance": "/accounting/aggregation", "stock-valuation": "/inventory/stock-valuation",
    });
  });

  it("the stock valuation display probe needs BOTH the view and the export code (the server answers 403 otherwise)", () => {
    const p = (held: string[]) => stockValuationProbe((c) => held.includes(c))!;
    expect(p(["company.stockbalance.export"])("company.stockbalance.export")).toBe(false);
    expect(p(["company.stockbalance.view"])("company.stockbalance.export")).toBe(false);
    expect(p(["company.stockbalance.export", "company.stockbalance.view"])("company.stockbalance.export")).toBe(true);
    expect(stockValuationProbe(undefined)).toBeUndefined();
  });
});

describe("C1 route hosts pass the session's own capability probe", () => {
  const open = async (perms: string[]) => {
    const client = signedIn({ getJson: vi.fn().mockReturnValue(new Promise(() => {})) } as never, perms);
    renderApp(client);
    await screen.findByTestId("company-name");
    window.location.hash = "#/inventory/stock-valuation";
    fireEvent(window, new HashChangeEvent("hashchange"));
  };
  afterEach(() => cleanup());

  it("a user who passes the route gate (export) but lacks the view code gets the PAGE's forbidden state, which only exists when the host passes auth.can (a permissive probe would render the form)", async () => {
    await open(["company.stockbalance.export"]);
    expect(await screen.findByTestId("stock-valuation-export-forbidden")).toBeTruthy();
    expect(screen.queryByTestId("stock-valuation-export")).toBeNull();
  });

  it("a holder of both codes gets the real first state", async () => {
    await open(["company.stockbalance.export", "company.stockbalance.view"]);
    expect(await screen.findByTestId("stock-valuation-export")).toBeTruthy();
    expect(screen.queryByTestId("stock-valuation-export-forbidden")).toBeNull();
  });
});

describe("C1 registered routes in the running shell", () => {
  const go = async (hash: string) => { await screen.findByTestId("company-name"); window.location.hash = hash; fireEvent(window, new HashChangeEvent("hashchange")); };
  beforeEach(() => { window.location.hash = ""; });
  afterEach(() => cleanup());

  it("reaches every registered route for a holder through the authenticated transport, and shows the standard denial to a user without the code", async () => {
    for (const s of REGISTERED_SCREENS) {
      const getJson = vi.fn().mockReturnValue(new Promise(() => {}));                         // never answers: the screen is mounted, nothing is invented
      const listCashAccounts = vi.fn().mockResolvedValue({ accounts: [], branches: [], can: { create: [], update: [], activate: [], revealNumber: [] } });
      const holder = signedIn({ getJson, listCashAccounts } as never, codesOf(s.access));
      const view = renderApp(holder);
      await go(`#${s.path}`);
      await waitFor(() => expect(screen.queryByTestId("forbidden")).toBeNull());
      await waitFor(() => expect(document.getElementById("content")?.querySelector("h1,h2")?.textContent?.trim(), s.path).toBeTruthy());
      expect(screen.queryByTestId("not-found"), s.path).toBeNull();
      view.unmount();
      const stranger = signedIn({ getJson } as never, ["company.profile.view"]);
      const v2 = renderApp(stranger);
      await go(`#${s.path}`);
      expect(await screen.findByTestId("forbidden"), s.path).toBeTruthy();
      v2.unmount();
    }
  });
});

import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { act, cleanup, render, screen, waitFor } from "@testing-library/react";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { afterEach, describe, expect, it, vi } from "vitest";
import { App, ROUTES } from "./App";
import { catalog } from "./messages";
import { signedIn } from "./test-utils";

/**
 * RM-3 (D-447, D-449): per-screen workspace width policy. jsdom has no layout, so this pins (1) the route to policy table, (2) that the shell publishes the policy of the
 * ACTIVE route on <main id="content"> in Arabic RTL and English LTR, with unknown routes bounded, and (3) the CSS contract. The measured widths are in
 * docs/QA/design-fidelity-audit/RM-3-EVIDENCE.md (getBoundingClientRect, Chromium).
 */
const here = dirname(fileURLToPath(import.meta.url));
const css = readFileSync(join(here, "app.css"), "utf8").replace(/\/\*[\s\S]*?\*\//g, "");

const OPERATIONAL = [
  "/", "/company/branches", "/company/warehouses", "/company/cash-accounts", "/company/accounts", "/company/imports", "/company/exchange-rates", "/company/cost-centers",
  "/company/taxes", "/company/pricing", "/company/history", "/company/parties", "/admin/party-proposals",
  "/accounting/journal", "/accounting/reports", "/accounting/cash-vouchers", "/accounting/cash-movement", "/accounting/cash-transfers", "/accounting/report-center",
  "/accounting/statements", "/accounting/statement-mapping", "/accounting/cheques", "/accounting/receivables",
  "/inventory/accounting", "/inventory/stock-balances", "/inventory/stock-documents", "/inventory/stocktakes", "/inventory/negative-stock", "/inventory/items", "/inventory/groups", "/inventory/units",
  "/commercial/documents",
  // Q-L34 (CLEARANCE-C1 section 3): the registered Lw16/Lw26/Lw27 report routes are operational screens (D-446/D-447); the statement import form is bounded.
  "/accounting/operational-reports", "/accounting/receivables-statement", "/accounting/receivables-ageing", "/accounting/cheque-report", "/accounting/cheque-due-alerts", "/accounting/aggregation",
  "/accounting/bank-reconciliation-report", "/commercial/reconciliation", "/commercial/daily-transactions", "/commercial/document-movement", "/commercial/document-flow", "/inventory/stock-valuation",
  "/inventory/tracking-reports", "/company/numbering-register", "/commercial/recurring-runs", "/company/print-templates", "/company/print-standard-templates",
].sort();
const BOUNDED = [
  "/account/security", "/company/details", "/company/details/general", "/company/currencies", "/company/fiscal-years", "/company/numbering", "/company/cost-center-policies",
  "/company/party-roles", "/company/attachment-retention", "/company/fiscal-closing", "/company/approval-policies", "/company/flow-mode", "/company/mfa-policy",
  "/accounting/bank-statement-import",
].sort();
const READING = ["/account/notes"];

const policyOf = (path: string) => ROUTES.find((r) => r.path === path)?.width ?? "bounded";
const real = ROUTES.filter((r) => !r.path.startsWith("/dev/"));

describe("route to width policy table (D-449)", () => {
  it("classifies every production route exactly as recorded, and nothing is left out", () => {
    expect(real.filter((r) => policyOf(r.path) === "operational").map((r) => r.path).sort()).toEqual(OPERATIONAL);
    expect(real.filter((r) => policyOf(r.path) === "bounded").map((r) => r.path).sort()).toEqual(BOUNDED);
    expect(real.filter((r) => policyOf(r.path) === "reading").map((r) => r.path).sort()).toEqual(READING);
    expect(OPERATIONAL.length + BOUNDED.length + READING.length).toBe(real.length);
  });
  it("only declares known policies, and development previews (unclassified) are bounded", () => {
    for (const r of ROUTES) expect(["operational", "bounded", "reading", undefined]).toContain(r.width);
    for (const r of ROUTES.filter((x) => x.path.startsWith("/dev/"))) expect(policyOf(r.path)).toBe("bounded");
  });
});

afterEach(cleanup);

describe.each([["en", "ltr"], ["ar", "rtl"]] as const)("shell publishes the active route's policy on main#content (%s, %s)", (loc, dir) => {
  const open = async (hash: string) => {
    // No permissions: a permissioned route renders the forbidden banner, which still sits inside the same <main> that carries the policy of the ROUTE (no page code runs).
    const c = signedIn({ selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }), listNotes: vi.fn().mockResolvedValue([]) }, []);
    localStorage.setItem("hasm.locale", loc);
    window.location.hash = hash;
    const prefs = createMemoryPreferenceStore();
    const view = render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}><WorkspaceLayoutProvider preferences={prefs}><App client={c} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
    await screen.findByTestId("view-menu-button");
    expect(document.documentElement.dir).toBe(dir);
    const main = document.getElementById("content")!;
    return { main, view };
  };
  // Behaviour for EVERY route of the table (mutation check: dropping widthPolicyAttrs from the shell, or ignoring ROUTES[].width, fails these).
  it.each(ROUTES.map((r) => r.path))("%s", async (path) => {
    const { main } = await open(`#${path}`);
    expect(main.getAttribute("data-width-policy")).toBe(policyOf(path));
  });
  it("operational routes are never bounded and the active route wins over the previous one", async () => {
    const { main } = await open("#/accounting/journal");
    expect(main.getAttribute("data-width-policy")).toBe("operational");
    await act(async () => { window.location.hash = "#/company/currencies"; });
    await waitFor(() => expect(document.getElementById("content")!.getAttribute("data-width-policy")).toBe("bounded"));
    await act(async () => { window.location.hash = "#/account/notes"; });
    await waitFor(() => expect(document.getElementById("content")!.getAttribute("data-width-policy")).toBe("reading"));
  });
  it("bounded (fail-safe) for an unknown route", async () => { expect((await open("#/no/such/screen")).main.getAttribute("data-width-policy")).toBe("bounded"); });
});

describe("CSS contract", () => {
  it("no universal cap: only non-operational content is capped, bounded by token, reading by its own token", () => {
    expect(css).not.toMatch(/--content-max\b(?!-)/);
    const base = /\.app-main \.content \{([^}]*)\}/.exec(css)![1]!;
    expect(base).toMatch(/max-width:\s*none/);                 // also neutralises the generic ".content { max-width: 60rem }", which would otherwise cap every operational screen at 960 px
    expect(base).toMatch(/margin-inline:\s*auto/);
    expect(css).toMatch(/\.app-main \.content:not\(\[data-width-policy="operational"\]\)\s*\{\s*max-width:\s*var\(--content-max-bounded\)/);
    expect(css).toMatch(/\.app-main \.content\[data-width-policy="reading"\]\s*\{\s*max-width:\s*var\(--content-max-reading\)/);
  });
  it("stretch guard: .fields keeps its column logic (1fr tracks, as before RM-3) and caps each unroled field at the M role maximum, start-aligned (logical properties: mirrored in RTL)", () => {
    const grid = /\n\.fields \{([^}]*)\}/.exec(css)![1]!;
    expect(grid).toMatch(/repeat\(auto-fit,\s*minmax\(14rem,\s*1fr\)\)/);   // same column count as before RM-3 at every width
    expect(css).toMatch(/\.fields > \.field:not\([^)]*\[data-field-size\]\)\s*\{[^}]*max-inline-size:\s*var\(--field-m-max\)[^}]*justify-self:\s*start/);
  });
  it("fallback guard: unroled fields of operational screens stop at the Fluid maximum; fields in tables are exempt", () => {
    expect(css).toMatch(/\[data-width-policy="operational"\] \.field:not\(\[data-field-size\], \.field-wide\)\s*\{\s*max-inline-size:\s*var\(--field-fluid-max\)/);
    expect(css).toMatch(/\[data-width-policy="operational"\] :is\(table, \[role="grid"\]\) \.field:not\(\[data-field-size\]\)\s*\{\s*max-inline-size:\s*none/);
  });
  it("computed style (jsdom cascade): operational content is uncapped, bounded and reading are capped, an unmarked content region is bounded", () => {
    const style = document.createElement("style");
    style.textContent = readFileSync(join(here, "../../../packages/ui/src/tokens.css"), "utf8") + readFileSync(join(here, "app.css"), "utf8");
    document.head.appendChild(style);
    const make = (policy: string | null) => {
      const shell = document.createElement("div"); shell.className = "app-main";
      const main = document.createElement("main"); main.className = "content"; if (policy) main.setAttribute("data-width-policy", policy);
      shell.appendChild(main); document.body.appendChild(shell); return main;
    };
    const mw = (m: HTMLElement) => getComputedStyle(m).maxWidth;
    try {
      expect(mw(make("operational"))).toBe("none");
      expect(mw(make("bounded"))).not.toBe("none");
      expect(mw(make(null))).not.toBe("none");
      expect(mw(make("reading"))).not.toBe(mw(make("bounded")));
    } finally { style.remove(); document.querySelectorAll(".app-main").forEach((e) => e.remove()); }
  });
  it("fallback guards by computed style (jsdom cascade): operational unroled fields stop at the Fluid maximum, roled, table and .fields fields follow their own rule", () => {
    const style = document.createElement("style");
    style.textContent = readFileSync(join(here, "../../../packages/ui/src/tokens.css"), "utf8") + readFileSync(join(here, "app.css"), "utf8");
    document.head.appendChild(style);
    const build = (policy: string, inner: string) => {
      const shell = document.createElement("div"); shell.className = "app-main";
      shell.innerHTML = `<main class="content" data-width-policy="${policy}">${inner}</main>`; document.body.appendChild(shell); return shell;
    };
    const cap = (el: Element | null) => getComputedStyle(el!).getPropertyValue("max-inline-size");
    try {
      const op = build("operational", `<div class="field" id="plain"></div><div class="field" data-field-size="l" id="roled"></div><table><tr><td><div class="field" id="intable"></div></td></tr></table><div class="fields"><div class="field" id="ingrid"></div></div>`);
      expect(cap(op.querySelector("#plain"))).toBe("1024px");
      expect(cap(op.querySelector("#ingrid"))).toBe("352px");
      expect(cap(op.querySelector("#intable"))).toBe("none");
      expect(cap(op.querySelector("#roled"))).not.toBe("1024px");
      const bounded = build("bounded", `<div class="field" id="b"></div>`);
      expect(cap(bounded.querySelector("#b"))).not.toBe("1024px");   // the fallback is for operational screens only
    } finally { style.remove(); document.querySelectorAll(".app-main").forEach((e) => e.remove()); }
  });
});

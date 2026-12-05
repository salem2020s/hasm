import { I18nProvider, PreferenceStoreProvider, WorkspaceLayoutProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { render, screen } from "@testing-library/react";
import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it, vi } from "vitest";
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
  "/accounting/statements", "/accounting/statement-mapping",
  "/inventory/accounting", "/inventory/stock-balances", "/inventory/stock-documents", "/inventory/stocktakes", "/inventory/negative-stock", "/inventory/items", "/inventory/groups", "/inventory/units",
  "/commercial/documents",
].sort();
const BOUNDED = [
  "/account/security", "/company/details", "/company/details/general", "/company/currencies", "/company/fiscal-years", "/company/numbering", "/company/cost-center-policies",
  "/company/party-roles", "/company/attachment-retention", "/company/fiscal-closing", "/company/approval-policies", "/company/flow-mode", "/company/mfa-policy",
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

describe.each([["en", "ltr"], ["ar", "rtl"]] as const)("shell publishes the active route's policy (%s, %s)", (loc, dir) => {
  const open = async (hash: string, extra: Record<string, unknown> = {}) => {
    const c = signedIn({ selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }), listNotes: vi.fn().mockResolvedValue([]), ...extra }, []);
    localStorage.setItem("hasm.locale", loc);
    window.location.hash = hash;
    const prefs = createMemoryPreferenceStore();
    render(<I18nProvider catalog={catalog}><PreferenceStoreProvider store={prefs}><WorkspaceLayoutProvider preferences={prefs}><App client={c} /></WorkspaceLayoutProvider></PreferenceStoreProvider></I18nProvider>);
    await screen.findByTestId("view-menu-button");
    expect(document.documentElement.dir).toBe(dir);
    return document.getElementById("content")!;
  };
  it("reading for the personal notes", async () => { expect((await open("#/account/notes")).getAttribute("data-width-policy")).toBe("reading"); });
  it("bounded for account security", async () => { expect((await open("#/account/security")).getAttribute("data-width-policy")).toBe("bounded"); });
  it("bounded (fail-safe) for an unknown route", async () => { expect((await open("#/no/such/screen")).getAttribute("data-width-policy")).toBe("bounded"); });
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
  it("stretch guard: .fields tracks are capped at the M role maximum and start-aligned (logical, so mirrored in RTL)", () => {
    const rule = /\n\.fields \{([^}]*)\}/.exec(css)![1]!;
    expect(rule).toMatch(/minmax\(14rem,\s*var\(--field-m-max\)\)/);
    expect(rule).toMatch(/justify-content:\s*start/);
    expect(rule).not.toMatch(/1fr/);
  });
});

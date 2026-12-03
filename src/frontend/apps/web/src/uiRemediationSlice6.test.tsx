import { fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { I18nProvider, CollapsibleFilters } from "@hasm/ui";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { Field, Loading, RowAction } from "./components";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, renderApp, signedIn } from "./test-utils";

/** UI remediation slice 6: F-014 shared Loading, F-016 one filter layout, F-018 one row action, F-036 aria-disabled cue, F-037 phone name column. Frontend only. */
const css = (f: string) => readFileSync(join(__dirname, f), "utf8");
const sources = import.meta.glob<string>(["./pages/*.tsx", "!./**/*.test.tsx"], { eager: true, query: "?raw", import: "default" });
const withI18n = (ui: React.ReactNode) => render(<I18nProvider catalog={catalog}>{ui}</I18nProvider>);
const A = (k: string) => catalog.ar[k]!;
beforeEach(() => { localStorage.clear(); sessionStorage.clear(); window.location.hash = ""; });

describe("F-014 shared Loading", () => {
  it("shows a spinner (decoration only) and the status text", () => {
    withI18n(<Loading />);
    const status = screen.getByRole("status");
    expect(status).toHaveTextContent(A("loading"));
    expect(status.querySelector(".loading-spinner")).toHaveAttribute("aria-hidden", "true");
    expect(screen.queryByRole("heading")).toBeNull();
  });
  it("keeps the page header when it has a title (same structure as ErrorState)", () => {
    withI18n(<Loading title="Chart" />);
    expect(screen.getByRole("heading", { level: 1, name: "Chart" })).toHaveAttribute("id", "page-title");
    expect(screen.getByRole("status")).toHaveTextContent(A("loading"));
  });
  it("the chart of accounts and the journal show their title while the first load is pending", async () => {
    const never = new Promise(() => undefined);
    renderApp(signedIn({ listAccounts: vi.fn().mockReturnValue(never), listJournal: vi.fn().mockReturnValue(never) }, [...ALL_PERMISSIONS, "company.accounts.view", "company.journal.view"]));
    await screen.findByTestId("company-name");
    for (const [hash, key] of [["#/company/accounts", "accounts.title"], ["#/accounting/journal", "jrn.title"]] as const) {
      window.location.hash = hash; fireEvent(window, new HashChangeEvent("hashchange"));
      expect(await screen.findByRole("heading", { level: 1, name: A(key) })).toBeInTheDocument();
      expect(screen.getByRole("status")).toHaveTextContent(A("loading"));
    }
  });
  it("the spinner is static for reduced motion and has a rule in app.css", () => {
    const c = css("app.css");
    expect(c).toMatch(/\.loading-spinner\s*\{[^}]*animation: loading-spin/);
    expect(c).toMatch(/prefers-reduced-motion: reduce\) \{ \.loading-spinner \{ animation: none/);
  });
});

describe("F-016 one filter layout", () => {
  it("the filter body is one responsive grid of its fields (scoped to the shared filter body, logical properties)", () => {
    const c = css("reportDesign.css");
    expect(c).toMatch(/\.report-filters-body:not\(\[hidden\]\)\s*\{[^}]*display: grid;[^}]*repeat\(auto-fill, minmax\(min\(100%, 14rem\), 1fr\)\)/);
    expect(c).not.toMatch(/(^|\n)\s*(\.field|input|select|button|\.toolbar)\s*\{/); // no global rule was added to the report stylesheet
  });
  it("no page wraps its filter fields in its own toolbar or form-level layout any more", () => {
    const bad: string[] = [];
    for (const [f, s] of Object.entries(sources)) for (const m of s.matchAll(/<CollapsibleFilters\b[\s\S]*?<\/CollapsibleFilters>/g)) if (/className="(toolbar|filters-row)"/.test(m[0])) bad.push(f);
    expect(bad).toEqual([]);
  });
  it("the shared component keeps hidden fields out of the layout and renders fields as direct children of the body", async () => {
    withI18n(<CollapsibleFilters summary="s"><Field id="x" label="X">{(a) => <input {...a} />}</Field><Field id="y" label="Y">{(a) => <input {...a} />}</Field></CollapsibleFilters>);
    const body = document.querySelector(".report-filters-body") as HTMLElement;
    expect(body.children).toHaveLength(2);
    expect(Array.from(body.children).every((c) => c.classList.contains("field"))).toBe(true);
    await userEvent.click(screen.getByTestId("report-filters-toggle"));
    expect(body).toHaveAttribute("hidden");
    expect(screen.getByLabelText("X")).toHaveValue("");
  });
});

describe("F-018 one row action", () => {
  it("RowAction is a plain button (type=button) with the shared class and passes props through", async () => {
    const onClick = vi.fn();
    render(<RowAction data-testid="ra" onClick={onClick} disabled={false}>Open</RowAction>);
    const b = screen.getByTestId("ra");
    expect(b).toHaveAttribute("type", "button");
    expect(b).toHaveClass("row-action");
    expect(b).not.toHaveClass("ghost");
    await userEvent.click(b);
    expect(onClick).toHaveBeenCalledTimes(1);
  });
  it("no list table cell holds a ghost-styled button (the journal's Open was the only one)", () => {
    const bad = Object.entries(sources).filter(([, s]) => /<td[^>]*><button[^>]*className="ghost"/.test(s)).map(([f]) => f);
    expect(bad).toEqual([]);
  });
  it("the journal list and the chart of accounts use the same RowAction", () => {
    expect(sources["./pages/Journal.tsx"]).toMatch(/<RowAction onClick=\{\(\) => setScreen\(\{ kind: "entry"/);
    expect(sources["./pages/ChartOfAccounts.tsx"]).toMatch(/<RowAction disabled=\{busy\} onClick=\{\(\) => openEditor\(\{ mode: "edit"/);
  });
  it("the journal's Open renders as the shared outlined row button", async () => {
    const header = { id: "j1", number: "JV-1", type: "normal", status: "posted", entryDate: "2026-03-10", description: "Rent", baseCurrency: "JOD", baseTotal: "100.0000", branchId: null, isReversal: false, reversesId: null, reversedById: null, adjustsId: null, revision: 1 };
    renderApp(signedIn({
      listJournal: vi.fn().mockResolvedValue({ entries: [header], total: ([header]).length, can: { create: true, approve: false, post: false, reverse: false, rateOverride: false, postInSoftClosed: false } }),
      listAccounts: vi.fn().mockResolvedValue({ accounts: [], settings: null, templates: [], usageChecksImplemented: true, can: {} }),
      getCurrencies: vi.fn().mockResolvedValue({ currencies: [{ code: "JOD", nameEn: "Dinar", minorUnits: 3, isBase: true, enabled: true, revision: 1 }], baseCurrency: "JOD", baseCurrencySelected: true, baseCurrencyLocked: false, can: {} }),
      listBranches: vi.fn().mockResolvedValue({ branches: [], limit: null, everCreated: null, can: {} }), listAllocatableCostCenters: vi.fn().mockResolvedValue({ costCenters: [] }),
    }, [...ALL_PERMISSIONS, "company.accounts.view", "company.journal.view", "company.currencies.view", "company.costcenters.view"]));
    await screen.findByTestId("company-name");
    window.location.hash = "#/accounting/journal"; fireEvent(window, new HashChangeEvent("hashchange"));
    const row = await screen.findByTestId("jrn-row-j1");
    const open = row.querySelector("button") as HTMLElement;
    expect(open).toHaveTextContent(A("jrn.open"));
    expect(open).toHaveClass("row-action");
    expect(open).not.toHaveClass("ghost");
  });
});

describe("F-036 / F-037 styles", () => {
  it("a busy aria-disabled button (the error-state Retry) looks unavailable and does not highlight on hover, base/primary/danger/ghost; the rule is scoped to busy buttons", () => {
    const c = css("app.css");
    expect(c).toMatch(/button\[aria-busy="true"\]\[aria-disabled="true"\],\n/);   // slice 7 (PR-397 L1): muted fill/text, no opacity (the focus ring keeps full strength)
    for (const v of ["button", "button.primary", "button.danger", "button.ghost"]) expect(c).toContain(`${v}[aria-busy="true"][aria-disabled="true"]:hover`);
    expect(c).not.toMatch(/(^|\n)\s*(\[aria-disabled|button\[aria-disabled)/);          // no rule for every aria-disabled control: menu items and combobox options keep their own rules
  });
  it("phones: report name cells keep a minimum width and break only overlong words (F-037, narrowed to td.report-name in slice 7); the code column rule is unchanged", () => {
    const c = css("reportDesign.css");
    expect(c).toMatch(/@media \(max-width: 48rem\) \{[^@]*\.report-table td\.report-name \{ min-inline-size: 7rem; overflow-wrap: break-word; \}/);
    expect(c).toContain(".report-table td.report-code bdi { display: inline-block; max-inline-size: min(6rem, 28vw);");
  });
});

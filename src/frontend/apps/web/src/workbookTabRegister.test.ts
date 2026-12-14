import { readFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";

/**
 * R4-7e: guard of the Revision 4 workbook tab register (tracker section 4: 63 workbook rows = 59 Retain + 4 Merge). The four Merge rows are folded into a header (R4-7a..7d, one tab fewer
 * than before); every other tab id, its order and its visibility condition (permission, kind or record state) must stay exactly as registered. A static source guard is used on purpose: it
 * needs no screen mocks, so one failing line names the screen and the tab, and it fails on a renamed, reordered, added, removed or ungated/re-gated tab. Changing a row here is a design decision
 * of the register, never a side effect of a screen edit. The behaviour of each tab strip is covered by the screen's own test file (tab switching keeps input, error indicators).
 * Limits: tabs are found by the `id: "x", label: t(` shape (a completeness count of `id: "...",` keys backs it for the screens with a single tab array); the strip-level gates of CashAccounts (bank kind) and Stocktakes (saved count) are pinned separately.
 * Gate text is the exact condition in the source, "" meaning always shown; a gate shared by consecutive tabs of one spread is listed on each of them.
 */
const here = dirname(fileURLToPath(import.meta.url));
const source = (screen: string) => readFileSync(join(here, "pages", `${screen}.tsx`), "utf8");

type Row = readonly [id: string, gate: string];
const REGISTER: Record<string, readonly Row[]> = {
  // Merge rows: the header-merged Details/General tab is gone (R4-7a..7d)
  CommercialDocuments: [["lines", ""], ["links", "doc"], ["history", "doc"]],
  StockDocuments: [["lines", ""], ["posting", "doc && status === 3"], ["history", "doc"]],
  Stocktakes: [["lines", "doc"], ["history", "doc"], ["adjustment", "doc?.adjustmentId"]],
  CashVouchers: [["lines", ""], ["history", "current"]],
  // Retain rows
  CompanyDetails: [["profile", ""], ["settings", ""]],
  CashAccounts: [["details", ""], ["bank", ""]],
  PartyRoles: [["customers", "data.customers"], ["suppliers", "data.suppliers"], ["reps", "data.reps"]],
  Taxes: [["taxes", ""], ["classes", ""], ["rules", ""], ["policy", ""]],
  Pricing: [["policy", ""], ["lists", ""], ["discounts", ""], ["groups", ""], ["quote", ""]],
  AttachmentRetention: [["policy", ""], ["holds", ""], ["preview", ""]],
  FlowModePolicy: [["policies", ""], ["history", ""]],
  LedgerReports: [["tb", ""], ["gl", ""]],
  InventoryAccounting: [["accounts", ""], ["groups", ""], ["versions", ""]],
  // S5 (#628): additive tracking read view, gated by company-wide tracking permission.
  // D1: the movement tab carries its own scope tabs (detail, subtotals by group, warehouse and item), always shown.
  StockBalances: [["balances", ""], ["movement", ""], ["detail", ""], ["groups", ""], ["warehouses", ""], ["items", ""], ["ledger", ""], ["reconciliation", ""], ["tracking", `auth.can("company.stocktracking.view")`]],
  NegativeStock: [["settings", "canSettings"], ["items", "canSettings"], ["obligations", ""], ["close", "canReport"]],
  InventoryItems: [["general", ""], ["units", ""], ["tracking", "goods"], ["tax", `item && auth.can("company.tax.view")`], ["attachments", `item && auth.can("company.attachments.view")`], ["barcodes", "item"]],
  Parties: [["details", ""], ["identity", ""], ["tax", `doc && auth.can("company.tax.view")`], ["attachments", `doc && auth.can("company.attachments.view")`], ["requests", "doc"]],
};
/** FinancialStatements builds its strip from KINDS (profit-and-loss, balance-sheet, trading-account). */
const STATEMENT_KINDS = ["profit-and-loss", "balance-sheet", "trading-account"];

/** The tab entries of a screen in source order, each with the condition of the spread that wraps it ("" when always shown). */
function tabsOf(src: string): Row[] {
  const out: Row[] = [];
  const re = /\bid: "([a-z_]+)", label: t\(/g;
  for (let m = re.exec(src); m; m = re.exec(src)) {
    const before = src.slice(0, m.index);
    const array = Math.max(before.lastIndexOf("const tabs"), before.lastIndexOf("tabs={["));
    const region = before.slice(array);
    // the nearest unclosed `...(COND ? [{` opens the gate; a closing `] : [])` after it ends it
    const gates = [...region.matchAll(/\.\.\.\((.+?) \? \[\{|\] : \[\]\)/g)];
    let open = "";
    for (const g of gates) open = g[1] === undefined ? "" : g[1];
    out.push([m[1], open]);
  }
  return out;
}

describe("R4-7e workbook tab register guard", () => {
  for (const [screen, rows] of Object.entries(REGISTER)) {
    it(`${screen}: tab ids, order and gating match the register`, () => {
      const src = source(screen);
      const found = tabsOf(src);
      expect(found.map((r) => r[0])).toEqual(rows.map((r) => r[0]));
      expect(found.map((r) => r[1])).toEqual(rows.map((r) => r[1]));
      // completeness: every `id: "..."` object key in the tab-array region is recognised (a tab with a hyphenated id or a non-t() label would otherwise be invisible)
      const idKeys = src.slice(Math.max(Math.min(...["const tabs", "tabs={["].map((k) => src.indexOf(k) < 0 ? Infinity : src.indexOf(k))), 0)).match(/\bid: "[^"]+",/g) ?? [];
      expect(idKeys.length).toBe(rows.length);
      expect(src).not.toMatch(/id: "details", label: t\("(commdoc|stock|stk|cashv)\./); // the merged rows never come back as a tab
    });
  }

  it("strip-level gates: no strip for a cashbox account or a new stocktake", () => {
    expect(source("CashAccounts")).toMatch(/\{?bank\s*\? <Tabs label=\{t\("cash\.tabs_label"\)\}[^\n]*\n\s*: detailsPanel/);
    expect(source("Stocktakes")).toMatch(/\{tabs\.length > 0 && <Tabs label=\{t\("stk\.tabs_label"\)\}/);
  });

  it("F-2: journal and cash transfer retain an Editor and saved-only History", () => {
    const journal = source("Journal");
    expect(tabsOf(journal)).toContainEqual(["editor", ""]);
    expect(tabsOf(journal)).toContainEqual(["history", ""]);
    expect(journal).toMatch(/\{h \? <Tabs label=\{t\("jrn.entry"\)\}/);
    expect(tabsOf(source("CashTransfers"))).toEqual([["editor", ""], ["history", "current"]]);
  });

  it("FinancialStatements: the three statement tabs, in order", () => {
    const src = source("FinancialStatements");
    expect(/const KINDS: StatementKind\[\] = \[([^\]]+)\]/.exec(src)?.[1].split(",").map((s) => s.trim().replace(/"/g, ""))).toEqual(STATEMENT_KINDS);
    expect(src).toMatch(/tabs=\{KINDS\.map\(/);
  });

  it("the register totals 64 tabs: 59 original retained tabs plus the S5 tracking tab and the four D1 movement scope tabs", () => {
    const retained = Object.values(REGISTER).reduce((n, rows) => n + rows.length, 0) + STATEMENT_KINDS.length;
    expect(retained).toBe(64);
    expect(Object.keys(REGISTER)).toHaveLength(17);
    expect(["CommercialDocuments", "StockDocuments", "Stocktakes", "CashVouchers"].reduce((n, k) => n + REGISTER[k].length, 0)).toBe(11); // merged screens: 11 retained tabs, the 4 Details/General rows are headers
    expect(retained - 1 - 4 - 11 + 4 + 11).toBe(63); // original workbook rows, excluding the additive S5 tab and the four D1 scope tabs
  });

  it("Merge screens keep their own strip test ids and a header above them", () => {
    for (const [screen, id] of [["CommercialDocuments", "commercial-tabs"], ["StockDocuments", "stock-tabs"], ["Stocktakes", "stk-tabs"], ["CashVouchers", "cv-tabs"]] as const) {
      const src = source(screen);
      expect(src, screen).toContain(`testId="${id}"`);
      expect(src.indexOf("<RecordHead"), screen).toBeGreaterThan(-1);
      expect(src.indexOf("<RecordHead"), screen).toBeLessThan(src.indexOf(`testId="${id}"`));
    }
  });
});

import { I18nProvider } from "@hasm/ui";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { beforeEach, describe, expect, it } from "vitest";
import { DEFAULT_FORMAT } from "./format";
import { catalog } from "./messages";
import { Amount, AmountCell, CollapsibleFilters, HideEmptyToggle, ReportFormatContext, ReportHeader, ReportRow, ReportSectionRow, ReportShell, ReportTable, visibleStatementLines } from "./reportComponents";

const A = (k: string) => catalog.ar[k]!;
const E = (k: string) => catalog.en[k]!;
const setup = (locale: "ar" | "en", ui: React.ReactNode, format = DEFAULT_FORMAT) => {
  localStorage.setItem("hasm.locale", locale);
  return render(<I18nProvider catalog={catalog}><ReportFormatContext.Provider value={format}>{ui}</ReportFormatContext.Provider></I18nProvider>);
};
beforeEach(() => { localStorage.clear(); });

describe("Amount / AmountCell (QA-19)", () => {
  it("shows thousands separators and the minor units, with left-to-right numerals in both languages", () => {
    for (const locale of ["ar", "en"] as const) {
      const { unmount } = setup(locale, <table><tbody><tr><AmountCell value="1234567.5000" testId="c" /></tr></tbody></table>);
      const cell = screen.getByTestId("c");
      expect(cell).toHaveTextContent("1,234,567.50");
      expect(cell).toHaveClass("num");                                     // end-aligned numeric column
      expect(cell.querySelector("bdi")).toHaveAttribute("dir", "ltr");
      unmount();
    }
  });
  it("never drops a non-zero digit and honours the currency precision", () => {
    setup("en", <><Amount value="12.3456" /><Amount value="100.1250" minDecimals={3} /><Amount value="7" minDecimals={0} /></>);
    expect(screen.getByText("12.3456")).toBeInTheDocument();
    expect(screen.getByText("100.125")).toBeInTheDocument();
    expect(screen.getByText("7")).toBeInTheDocument();
  });
  it("renders a negative amount with a real minus and the negative marker, never like a positive", () => {
    setup("ar", <><Amount value="-150.0000" /><Amount value="150.0000" /></>);
    const neg = screen.getByText("−150.00");
    expect(neg).toHaveAttribute("data-negative", "true");
    expect(neg).toHaveClass("amount-negative");
    const pos = screen.getByText("150.00");
    expect(pos).not.toHaveAttribute("data-negative");
    expect(pos).not.toHaveClass("amount-negative");
  });
  it("shows zero without a sign, muted but present, and nothing for an absent value", () => {
    const { container } = setup("en", <><Amount value="-0.0000" /><Amount value={null} /></>);
    expect(screen.getByText("0.00")).toHaveClass("amount-zero");
    expect(container.querySelectorAll("bdi")).toHaveLength(1);
  });
  it("uses the company numerals", () => {
    setup("ar", <Amount value="1234.5" />, { ...DEFAULT_FORMAT, numeralSystem: "arabic-indic" });
    expect(screen.getByText("١,٢٣٤.٥٠")).toBeInTheDocument();
  });
});

describe("ReportHeader / ReportShell (QA-19)", () => {
  it("states the report title, company, period and currency in Arabic and in English", () => {
    for (const [locale, lbl] of [["ar", A], ["en", E]] as const) {
      const { unmount } = setup(locale, <ReportShell title="TB" company="Amal Co" period="2026-01-01 .. 2026-12-31" currency="JOD" facts={[{ label: "x", value: "y" }]}>body</ReportShell>);
      expect(screen.getByRole("heading", { level: 2, name: "TB" })).toBeInTheDocument();
      expect(screen.getByTestId("report-company")).toHaveTextContent("Amal Co");
      expect(screen.getByTestId("report-period")).toHaveTextContent("2026-01-01 .. 2026-12-31");
      expect(screen.getByTestId("report-currency")).toHaveTextContent("JOD");
      expect(screen.getByText(lbl("rd.company"))).toBeInTheDocument();
      expect(screen.getByText(lbl("rd.period"))).toBeInTheDocument();
      expect(screen.getByText(lbl("rd.currency"))).toBeInTheDocument();
      expect(screen.getByRole("region", { name: "TB" })).toHaveTextContent("body");
      unmount();
    }
  });
  it("omits the facts that are not known", () => {
    setup("en", <ReportHeader title="T" />);
    expect(screen.queryByTestId("report-company")).not.toBeInTheDocument();
  });
});

describe("CollapsibleFilters (QA-19)", () => {
  function Harness() {
    const [report, setReport] = useState<string | null>(null);
    const [name, setName] = useState("");
    return (
      <>
        <CollapsibleFilters summary="2026" actions={<button type="button" onClick={() => setReport("generated")}>show</button>}>
          <input aria-label="name" value={name} onChange={(e) => setName(e.target.value)} />
        </CollapsibleFilters>
        {report && <p data-testid="report">{report}</p>}
      </>
    );
  }
  it("collapses after generating without losing the report, the typed input or the actions, and expands again", async () => {
    setup("en", <Harness />);
    await userEvent.type(screen.getByLabelText("name"), "abc");
    await userEvent.click(screen.getByText("show"));
    const toggle = screen.getByTestId("report-filters-toggle");
    expect(toggle).toHaveAttribute("aria-expanded", "true");
    expect(toggle).toHaveTextContent(E("rd.filters_hide"));
    await userEvent.click(toggle);
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    expect(toggle).toHaveTextContent(E("rd.filters_show"));
    expect(screen.getByLabelText("name").closest("[hidden]")).not.toBeNull();   // hidden, still mounted
    expect(screen.getByTestId("report-filters-summary")).toHaveTextContent("2026");
    expect(screen.getByTestId("report")).toHaveTextContent("generated");
    expect(screen.getByText("show")).toBeVisible();                                                // the action stays reachable
    await userEvent.click(toggle);
    expect(screen.getByLabelText("name")).toHaveValue("abc");
    expect(screen.queryByTestId("report-filters-summary")).not.toBeInTheDocument();
  });
  it("labels the toggle in Arabic and is keyboard operable", async () => {
    setup("ar", <Harness />);
    const toggle = screen.getByTestId("report-filters-toggle");
    expect(toggle).toHaveTextContent(A("rd.filters_hide"));
    toggle.focus();
    await userEvent.keyboard("{Enter}");
    expect(toggle).toHaveTextContent(A("rd.filters_show"));
    expect(toggle).toHaveAttribute("aria-controls");
  });
});

describe("ReportTable rows and hide-empty (QA-19)", () => {
  it("renders section, line, subtotal and total rows with distinct kinds", () => {
    setup("en", (
      <ReportTable testId="t">
        <tbody>
          <ReportSectionRow colSpan={2} testId="s">Revenue</ReportSectionRow>
          <ReportRow testId="l"><td>Sales</td><AmountCell value="1000" /></ReportRow>
          <ReportRow kind="subtotal" testId="st"><td>Total revenue</td><AmountCell value="1000" /></ReportRow>
          <ReportRow kind="total" testId="tt"><td>Net</td><AmountCell value="-40" /></ReportRow>
        </tbody>
      </ReportTable>
    ));
    expect(screen.getByTestId("s")).toHaveClass("report-row-section");
    expect(within(screen.getByTestId("s")).getByRole("columnheader")).toHaveAttribute("colspan", "2");
    expect(screen.getByTestId("l")).toHaveClass("report-row-line");
    expect(screen.getByTestId("st")).toHaveClass("report-row-subtotal");
    expect(screen.getByTestId("tt")).toHaveClass("report-row-total");
    expect(screen.getByTestId("tt")).toHaveTextContent("−40.00");
  });

  it("only opts into a separate named focus stop when given a scroll label", () => {
    setup("en", <>
      <ReportTable testId="plain" caption="Plain result"><tbody /></ReportTable>
      <ReportTable testId="wide" scrollLabel="Wide result"><tbody /></ReportTable>
    </>);
    expect(screen.getByTestId("plain").parentElement).not.toHaveAttribute("tabindex");
    expect(screen.getByRole("region", { name: "Wide result" })).toHaveAttribute("tabindex", "0");
  });

  const L = (kind: string, key: string, current = "0.0000", comparative: string | null = null) => ({ kind, key, current, comparative, change: null as string | null });
  const lines = [
    L("header", "assets"), L("account", "assets", "0.0000"), L("account", "assets", "-5.0000"), L("subtotal", "total_assets", "-5.0000"),
    L("header", "liabilities"), L("account", "liabilities", "0.0000"), L("subtotal", "total_liabilities", "0.0000"),
    L("header", "equity"), L("account", "equity", "0.0000", "3.0000"), L("subtotal", "total_equity", "0.0000", "3.0000"),
    L("total", "net_result", "0.0000"),
  ];
  it("shows everything by default", () => {
    expect(visibleStatementLines(lines, false)).toEqual({ lines, hidden: 0 });
  });
  it("hides only all-zero accounts and the fully empty section, never a non-zero balance, a comparative figure or a total", () => {
    const { lines: v, hidden } = visibleStatementLines(lines, true);
    expect(hidden).toBe(4);                                                  // zero asset account, empty liabilities header + account + subtotal
    expect(v.map((l) => `${l.kind}:${l.key}:${l.current}`)).toEqual([
      "header:assets:0.0000", "account:assets:-5.0000", "subtotal:total_assets:-5.0000",
      "header:equity:0.0000", "account:equity:0.0000", "subtotal:total_equity:0.0000", "total:net_result:0.0000",
    ]);
  });
  it("keeps a section whose subtotal is not zero even when every account line is zero", () => {
    const sec = [L("header", "x"), L("account", "x", "0.0000"), L("subtotal", "total_x", "9.0000")];
    expect(visibleStatementLines(sec, true).lines.map((l) => l.kind)).toEqual(["header", "subtotal"]);
  });
  it("QA-033: hides an empty group (header + zero subtotal, no children), a parent whose sub-groups are all empty, keeps comparative-only and note rows, compares decimals as text", () => {
    const l = [
      L("header", "empty_group"), L("subtotal", "total_empty_group", "0.00"),
      L("header", "parent"), L("header", "child"), L("account", "child", "0.0000"), L("subtotal", "total_child", "0.0000"), L("subtotal", "total_parent", "0.0000"),
      L("header", "cmp"), L("account", "cmp", "0.0000", "0.0001"), L("subtotal", "total_cmp", "0.0000", "0.0001"),
      L("header", "noted"), L("note", "noted_note", "0.0000"), L("subtotal", "total_noted", "0.0000"),
      L("header", "tiny"), L("account", "tiny", "0.0001"), L("subtotal", "total_tiny", "0.0001"),
      L("header", "dangling"),
      L("total", "net_result", "0.0000"),
    ];
    const { lines: v } = visibleStatementLines(l, true);
    expect(v.map((x) => x.key)).toEqual(["cmp", "cmp", "total_cmp", "noted", "noted_note", "total_noted", "tiny", "tiny", "total_tiny", "net_result"]); // H-4: a bare heading directly above a total is hidden
  });
  it("M1: a header without subtotal stays while any nested descendant is visible (exact strings, nothing recomputed)", () => {
    const keys = (l: ReturnType<typeof L>[]) => visibleStatementLines(l, true).lines.map((x) => `${x.key}:${x.current}`);
    expect(keys([L("header", "p"), L("header", "c"), L("account", "a1", "0.00"), L("account", "a2", "5.00"), L("header", "q"), L("account", "a3", "1.00")]))
      .toEqual(["p:0.0000", "c:0.0000", "a2:5.00", "q:0.0000", "a3:1.00"]);
    // deeper nesting: only the deepest account is non-zero
    expect(keys([L("header", "p"), L("header", "c"), L("header", "d"), L("account", "z", "0.00"), L("account", "y", "0.01")]))
      .toEqual(["p:0.0000", "c:0.0000", "d:0.0000", "y:0.01"]);
    // nothing survives below: every bare header and zero row goes
    expect(keys([L("header", "p"), L("header", "c"), L("account", "a1", "0.00")])).toEqual([]);
    // with-subtotal branch unchanged
    expect(keys([L("header", "p"), L("account", "p", "0.00"), L("subtotal", "total_p", "0.00")])).toEqual([]);
  });
  it("H-4 follow-up: zero total_unclassified_* subtotals hide with their section; a non-zero variant, a nested header's subtotal and grand totals stay; an unrelated subtotal ends the scope", () => {
    const keys = (l: ReturnType<typeof L>[]) => visibleStatementLines(l, true).lines.map((x) => `${x.key}:${x.current}`);
    // real shape of the profit-and-loss unclassified block, everything zero: header, accounts and both subtotals go, the grand total stays
    expect(keys([L("header", "unclassified"), L("account", "unclassified", "0.00"), L("account", "unclassified", "0.00"),
      L("subtotal", "total_unclassified_revenue", "0.00"), L("subtotal", "total_unclassified_expenses", "0.00"), L("total", "net_profit", "0.00")])).toEqual(["net_profit:0.00"]);
    // one non-zero variant keeps the header and both subtotals (conservative: a surviving section is shown whole), only the zero accounts go
    expect(keys([L("header", "unclassified"), L("account", "unclassified", "0.00"), L("account", "unclassified", "0.00"),
      L("subtotal", "total_unclassified_revenue", "0.00"), L("subtotal", "total_unclassified_expenses", "0.01"), L("total", "net_profit", "-0.01")]))
      .toEqual(["unclassified:0.0000", "total_unclassified_revenue:0.00", "total_unclassified_expenses:0.01", "net_profit:-0.01"]);
    // offsetting comparative keeps the zero-net subtotal
    expect(visibleStatementLines([L("header", "unclassified"), L("subtotal", "total_unclassified_assets", "0.00", "2.00")], true).lines).toHaveLength(2);
    // an unrelated subtotal ends the scope: the later non-zero row belongs to something else and does not keep the bare header
    expect(keys([L("header", "orphan"), L("subtotal", "total_other", "0.00"), L("account", "z", "5.00")])).toEqual(["total_other:0.00", "z:5.00"]);
    // a nested header's own subtotal does not end the parent's scope
    expect(keys([L("header", "p"), L("header", "c"), L("account", "a", "3.00"), L("subtotal", "total_c", "3.00"), L("account", "b", "0.00")]))
      .toEqual(["p:0.0000", "c:0.0000", "a:3.00", "total_c:3.00"]);
  });
  it("H-4: bare headers above a total or above only hidden rows go; levels bound a header's scope; nested content keeps parents; offsetting rows and grand totals stay; off restores all", () => {
    const LV = (kind: string, key: string, level: number, current = "0.0000", comparative: string | null = null) => ({ ...L(kind, key, current, comparative), level });
    const keys = (l: ReturnType<typeof LV>[]) => visibleStatementLines(l, true).lines.map((x) => x.key);
    // bare section header directly above a zero group total / the grand total
    expect(keys([LV("header", "sec", 0), LV("total", "grand", 0, "7.00")])).toEqual(["grand"]);
    // sibling bare header followed by a sibling with content: levels end the first header's scope
    expect(keys([LV("header", "a", 1), LV("account", "a1", 2, "0.00"), LV("header", "b", 1), LV("account", "b1", 2, "3.00"), LV("total", "grand", 0, "3.00")])).toEqual(["b", "b1", "grand"]);
    // parent kept while a nested nonzero row survives
    expect(keys([LV("header", "p", 0), LV("header", "c", 1), LV("account", "z", 2, "0.00"), LV("header", "d", 1), LV("account", "y", 2, "0.01"), LV("total", "grand", 0)])).toEqual(["p", "d", "y", "grand"]);
    // offsetting nonzero values: a row with a nonzero comparative or change is NOT hidden although its current is zero; a grand total of zero is kept
    expect(keys([LV("header", "h", 0), LV("account", "off", 1, "0.00", "5.00"), LV("account", "off2", 1, "0.00", "-5.00"), LV("total", "grand", 0, "0.00", "0.00")])).toEqual(["h", "off", "off2", "grand"]);
    // option off restores every line, nothing recomputed
    const all = [LV("header", "sec", 0), LV("total", "grand", 0, "7.00")];
    expect(visibleStatementLines(all, false).lines).toEqual(all);
  });
  it("states how many rows are hidden", async () => {
    function H() { const [on, setOn] = useState(false); return <HideEmptyToggle checked={on} onChange={setOn} hiddenCount={3} />; }
    setup("en", <H />);
    expect(screen.queryByTestId("report-hidden-count")).not.toBeInTheDocument();
    await userEvent.click(screen.getByTestId("report-hide-empty"));
    expect(screen.getByTestId("report-hidden-count")).toHaveTextContent("3");
  });
});

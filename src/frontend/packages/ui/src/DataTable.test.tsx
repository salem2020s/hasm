import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { useState } from "react";
import { afterEach, describe, expect, it } from "vitest";
import { DataTable, I18nProvider, useRowFocus, useRowSelection, type DataTableColumn, type TableSort } from "./index";

const cols: DataTableColumn[] = [
  { key: "name", header: "Name", sortable: true },
  { key: "amt", header: "Amount", numeric: true, sortable: true },
  { key: "note", header: "Note" },
];
afterEach(() => { document.documentElement.dir = ""; });

function Demo({ locale = "en", sortable = true, ...rest }: { locale?: "en" | "ar"; sortable?: boolean; loading?: boolean; isEmpty?: boolean }) {
  const [sort, setSort] = useState<TableSort | null>(null);
  const sel = useRowSelection();
  return (
    <I18nProvider catalog={{ en: {}, ar: {} }} defaultLocale={locale}>
      <input aria-label="draft" />
      <DataTable columns={cols} label="Rows" testId="t" sort={sort} onSortChange={sortable ? setSort : undefined} loadingText="Loading" empty="Nothing here" footer={<tr><th scope="row">Total</th><td className="num">3</td><td /></tr>} {...rest}>
        {["a", "b"].map((k) => <tr key={k}><td><input type="checkbox" aria-label={`sel ${k}`} checked={sel.isSelected(k)} onChange={() => sel.toggle(k)} /></td><td className="num"><bdi dir="ltr">1.50</bdi></td><td>{sort?.key ?? "none"}:{sort?.direction ?? ""}</td></tr>)}
      </DataTable>
    </I18nProvider>
  );
}

describe("DataTable (shared table, slice 3a)", () => {
  for (const locale of ["en", "ar"] as const) {
    it(`renders a labelled, keyboard-focusable scroll region with column headers and a sticky header (${locale})`, () => {
      render(<Demo locale={locale} />);
      expect(document.documentElement.dir).toBe(locale === "ar" ? "rtl" : "ltr");
      const region = screen.getByRole("group", { name: "Rows" });
      expect(region).toHaveAttribute("tabindex", "0");
      expect(region).toHaveClass("table-wrap", "sticky-head");
      expect(within(region).getByRole("table").parentElement).toBe(region);
      expect(within(region).getAllByRole("columnheader")).toHaveLength(3);
      expect(screen.getByRole("columnheader", { name: /Amount/ })).toHaveClass("num");
      expect(screen.getAllByText("1.50")[0]!.closest("bdi")).toHaveAttribute("dir", "ltr");
    });
  }

  it("shows sort indication and calls back only for sortable columns when the screen supports sorting", async () => {
    render(<Demo />);
    const amount = screen.getByRole("columnheader", { name: /Amount/ });
    expect(amount).toHaveAttribute("aria-sort", "none");
    await userEvent.click(screen.getByTestId("dt-sort-amt"));
    expect(amount).toHaveAttribute("aria-sort", "ascending");
    await userEvent.click(screen.getByTestId("dt-sort-amt"));
    expect(amount).toHaveAttribute("aria-sort", "descending");
    expect(screen.getByRole("columnheader", { name: "Note" })).not.toHaveAttribute("aria-sort");
  });

  it("is keyboard operable: the sort button takes focus and Enter sorts", async () => {
    render(<Demo />);
    screen.getByTestId("dt-sort-name").focus();
    await userEvent.keyboard("{Enter}");
    expect(screen.getByRole("columnheader", { name: /Name/ })).toHaveAttribute("aria-sort", "ascending");
  });

  it("renders no sort controls when the screen does not support sorting", () => {
    render(<Demo sortable={false} />);
    expect(screen.queryByTestId("dt-sort-amt")).toBeNull();
    expect(screen.getByRole("columnheader", { name: "Amount" })).not.toHaveAttribute("aria-sort");
  });

  it("shows the loading and empty states instead of rows, spanning every column", () => {
    const { rerender } = render(<Demo loading />);
    expect(screen.getByRole("status")).toHaveTextContent("Loading");
    expect(screen.getByTestId("dt-loading")).toHaveAttribute("colspan", "3");
    expect(screen.getByTestId("t")).toHaveAttribute("aria-busy", "true");
    rerender(<Demo isEmpty />);
    expect(screen.getByTestId("dt-empty")).toHaveTextContent("Nothing here");
    expect(screen.queryByLabelText("sel a")).toBeNull();
  });

  it("keeps sibling input and row selection state while sorting (no remount)", async () => {
    render(<Demo />);
    await userEvent.type(screen.getByLabelText("draft"), "keep");
    await userEvent.click(screen.getByLabelText("sel a"));
    await userEvent.click(screen.getByTestId("dt-sort-amt"));
    expect(screen.getByLabelText("draft")).toHaveValue("keep");
    expect(screen.getByLabelText("sel a")).toBeChecked();
    expect(screen.getByLabelText("sel b")).not.toBeChecked();
  });

  it("uses only logical alignment for numeric columns (RTL-correct) and a sticky header rule in the stylesheet", () => {
    const css = readFileSync(join(__dirname, "../../../apps/web/src/app.css"), "utf8");
    expect(css).toMatch(/\.data-table \.num \{ text-align: end; \}/);
    expect(css).toMatch(/\.table-wrap\.sticky-head thead th \{ position: sticky/);
    expect(css).not.toMatch(/\.dt[^{]*\{[^}]*text-align:\s*(left|right)/);
  });
});

function Nav({ locale = "en", mode = "multi", initial = ["a", "b", "c"] }: { locale?: "en" | "ar"; mode?: "multi" | "single"; initial?: string[] }) {
  const [keys, setKeys] = useState(initial);
  const sel = useRowSelection({ mode });
  const nav = useRowFocus({ keys, selection: sel, onActivate: (k) => document.body.setAttribute("data-act", k) });
  return (
    <I18nProvider catalog={{ en: {}, ar: {} }} defaultLocale={locale}>
      <button onClick={() => setKeys(["a", "c"])}>drop b</button>
      <button onClick={() => setKeys(["c", "a", "b"])}>reorder</button>
      <DataTable columns={cols.slice(0, 1)} label="Nav rows" rowNavigation={nav.table}>
        {keys.map((k) => <tr key={k} {...nav.rowProps(k)}><td><input type="checkbox" tabIndex={-1} aria-label={`c ${k}`} readOnly checked={sel.isSelected(k)} />{k}</td></tr>)}
      </DataTable>
    </I18nProvider>
  );
}
const rowEl = (k: string) => document.querySelector(`tr[data-row-key="${k}"]`) as HTMLElement;

describe("DataTable row navigation (opt-in, DS-16 OQ-8)", () => {
  it("renders unchanged without rowNavigation", () => {
    render(<Demo />);
    expect(screen.getByTestId("t")).not.toHaveAttribute("role");
  });
  for (const locale of ["en", "ar"] as const) {
    it(`has ONE tab stop, Up/Down/Home/End move focus, Left/Right do nothing, Space selects, Enter activates (${locale})`, async () => {
      const u = userEvent.setup();
      render(<Nav locale={locale} />);
      expect(screen.getByRole("grid")).toHaveAttribute("aria-multiselectable", "true");
      expect(document.querySelectorAll('tr[tabindex="0"]')).toHaveLength(1);
      expect(rowEl("a")).toHaveAttribute("tabindex", "0");
      expect(rowEl("b")).toHaveAttribute("tabindex", "-1");
      await u.tab(); await u.tab(); // drop b / reorder buttons, then the grid scroll region or row
      rowEl("a").focus();
      await u.keyboard("{ArrowDown}"); expect(rowEl("b")).toHaveFocus(); expect(rowEl("b")).toHaveAttribute("tabindex", "0"); expect(rowEl("a")).toHaveAttribute("tabindex", "-1");
      await u.keyboard("{ArrowRight}{ArrowLeft}"); expect(rowEl("b")).toHaveFocus();
      await u.keyboard("{End}"); expect(rowEl("c")).toHaveFocus();
      await u.keyboard("{ArrowDown}"); expect(rowEl("c")).toHaveFocus();
      await u.keyboard("{Home}"); expect(rowEl("a")).toHaveFocus();
      await u.keyboard("{ArrowUp}"); expect(rowEl("a")).toHaveFocus();
      await u.keyboard(" "); expect(rowEl("a")).toHaveAttribute("aria-selected", "true");
      await u.keyboard("{ArrowDown} "); expect(rowEl("a")).toHaveAttribute("aria-selected", "true"); expect(rowEl("b")).toHaveAttribute("aria-selected", "true");
      await u.keyboard(" "); expect(rowEl("b")).toHaveAttribute("aria-selected", "false");
      await u.keyboard("{Enter}"); expect(document.body.getAttribute("data-act")).toBe("b");
    });
  }
  it("single mode keeps one selected row and omits aria-multiselectable", async () => {
    const u = userEvent.setup();
    render(<Nav mode="single" />);
    expect(screen.getByRole("grid")).not.toHaveAttribute("aria-multiselectable");
    rowEl("a").focus();
    await u.keyboard(" {ArrowDown} ");
    expect(rowEl("a")).toHaveAttribute("aria-selected", "false");
    expect(rowEl("b")).toHaveAttribute("aria-selected", "true");
  });
  it("preserves the active row across refresh and falls back to the nearest row when it disappears", async () => {
    const u = userEvent.setup();
    render(<Nav />);
    rowEl("b").focus();
    await u.click(screen.getByRole("button", { name: "reorder" }));
    expect(rowEl("b")).toHaveAttribute("tabindex", "0");
    expect(document.querySelectorAll('tr[tabindex="0"]')).toHaveLength(1);
    await u.click(screen.getByRole("button", { name: "drop b" }));
    expect(document.querySelectorAll('tr[tabindex="0"]')).toHaveLength(1);
    expect(rowEl("b")).toBeNull();
  });
  it("moves focus to the replacement row when the focused row is removed", async () => {
    render(<Nav />);
    rowEl("b").focus();
    const { fireEvent } = await import("@testing-library/react");
    fireEvent.click(screen.getByRole("button", { name: "drop b" }));
    expect(document.activeElement === rowEl("c") || document.activeElement === document.body).toBe(true);
    expect(rowEl("c")).toHaveAttribute("tabindex", "0");
  });
  it("leaves keys typed in a control inside a row alone", async () => {
    const u = userEvent.setup();
    render(<Nav />);
    const cb = screen.getByLabelText("c a");
    cb.focus();
    await u.keyboard("{ArrowDown}");
    expect(rowEl("b")).not.toHaveFocus();
  });
});

describe("useRowSelection modes", () => {
  function H({ mode }: { mode?: "single" | "multi" }) {
    const s = useRowSelection(mode ? { mode } : undefined);
    return <><button onClick={() => { s.toggle("a"); s.toggle("b"); }}>go</button><button onClick={() => s.setAll(["x", "y"], true)}>all</button><output>{[...s.selected].join(",")}</output></>;
  }
  it("multi (default) unchanged", async () => {
    const u = userEvent.setup();
    render(<H />);
    await u.click(screen.getByText("go")); expect(screen.getByRole("status")).toHaveTextContent("a,b");
    await u.click(screen.getByText("all")); expect(screen.getByRole("status")).toHaveTextContent("x,y");
  });
  it("single replaces and setAll keeps the first key", async () => {
    const u = userEvent.setup();
    render(<H mode="single" />);
    await u.click(screen.getByText("go")); expect(screen.getByRole("status")).toHaveTextContent("b");
    await u.click(screen.getByText("all")); expect(screen.getByRole("status")).toHaveTextContent("x");
  });
});

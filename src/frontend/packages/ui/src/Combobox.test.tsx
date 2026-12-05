import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { Combobox, I18nProvider, normalizeSearch, WINDOW_THRESHOLD, type ComboboxOption } from "./index";

const catalog = {
  ar: { "combobox.clear": "مسح الاختيار", "combobox.empty": "لا توجد نتائج مطابقة.", "combobox.count": "{n} نتيجة", "combobox.toggle": "إظهار الخيارات" },
  en: { "combobox.clear": "Clear selection", "combobox.empty": "No matches.", "combobox.count": "{n} results", "combobox.toggle": "Show options" },
};
const countries: ComboboxOption[] = [
  { value: "SY", code: "SY", label: "Syria", labelAr: "سوريا", labelEn: "Syria" },
  { value: "SA", code: "SA", label: "Saudi Arabia", labelAr: "المملكة العربية السعودية", labelEn: "Saudi Arabia" },
  { value: "AE", code: "AE", label: "United Arab Emirates", labelAr: "الإمارات العربية المتحدة", labelEn: "United Arab Emirates" },
  { value: "EG", code: "EG", label: "Egypt", labelAr: "مصر", labelEn: "Egypt", disabled: true },
  { value: "JO", code: "JO", label: "Jordan", labelAr: "الأردن", labelEn: "Jordan" },
];

function Host({ options = countries, initial = "", locale = "en", onChange, clearable, disabled }: { options?: ComboboxOption[]; initial?: string; locale?: "en" | "ar"; onChange?: (v: string) => void; clearable?: boolean; disabled?: boolean }) {
  localStorage.setItem("hasm.locale", locale);
  const [v, setV] = useState(initial);
  return (
    <I18nProvider catalog={catalog}>
      <form onSubmit={(e) => { e.preventDefault(); screen.getByTestId("out").textContent = "submitted"; }}>
        <label htmlFor="c">Country</label>
        <Combobox id="c" options={options} value={v} clearable={clearable} disabled={disabled} placeholder="Select" onChange={(x) => { setV(x); onChange?.(x); }} />
        <div data-testid="out" data-value={v} />
      </form>
    </I18nProvider>
  );
}
const input = () => screen.getByRole("combobox", { name: "Country" }) as HTMLInputElement;
const optionTexts = () => screen.queryAllByRole("option").map((o) => o.textContent);

describe("normalizeSearch", () => {
  it("folds case, Latin accents, Arabic diacritics, alef/hamza forms, ta marbuta and digits", () => {
    expect(normalizeSearch("  CaFé  ")).toBe("cafe");
    expect(normalizeSearch("مَدينَةُ")).toBe(normalizeSearch("مدينه"));
    expect(normalizeSearch("أحمد إبراهيم آدم")).toBe("احمد ابراهيم ادم");
    expect(normalizeSearch("مؤسسة")).toBe(normalizeSearch("موسسه"));
    expect(normalizeSearch("مئة")).toBe(normalizeSearch("ميه"));
    expect(normalizeSearch("الأردن")).toBe(normalizeSearch("الاردن"));
    expect(normalizeSearch("١٢٣")).toBe("123");
    expect(normalizeSearch("۴۵۶")).toBe("456");
    expect(normalizeSearch("كـتـاب")).toBe("كتاب");           // tatweel
  });
});

describe("Combobox (English, LTR)", () => {
  beforeEach(() => localStorage.clear());

  it("exposes the ARIA combobox pattern and is named by its label", async () => {
    render(<Host />);
    const box = input();
    expect(box).toHaveAttribute("aria-autocomplete", "list");
    expect(box).toHaveAttribute("aria-expanded", "false");
    expect(box).toHaveAttribute("aria-controls");
    await userEvent.click(box);
    expect(box).toHaveAttribute("aria-expanded", "true");
    const list = screen.getByRole("listbox");
    expect(list.id).toBe(box.getAttribute("aria-controls"));
    expect(screen.getAllByRole("option")).toHaveLength(5);
    expect(box.getAttribute("aria-activedescendant")).toBe(screen.getAllByRole("option")[0].id);
  });

  it("filters by typed code, name fragments and the other language, and ranks code matches first", async () => {
    render(<Host />);
    await userEvent.click(input());
    await userEvent.keyboard("sa");
    expect(optionTexts()[0]).toBe("SASaudi Arabia");              // code prefix first
    await userEvent.clear(input());
    await userEvent.keyboard("arab emir");                         // several tokens, any order
    expect(optionTexts()).toEqual(["AEUnited Arab Emirates"]);
    await userEvent.clear(input());
    await userEvent.keyboard("الاردن");                            // Arabic name without hamza finds Jordan
    expect(optionTexts()).toEqual(["JOJordan"]);
    await userEvent.clear(input());
    await userEvent.keyboard("zzz");
    expect(screen.getAllByText("No matches.").length).toBeGreaterThan(0);
    expect(screen.queryAllByRole("option")).toHaveLength(0);
  });

  it("selects with ArrowDown/Enter, skips disabled options, supports Home/End and never submits the form while open", async () => {
    const onChange = vi.fn();
    render(<Host onChange={onChange} />);
    await userEvent.click(input());
    await userEvent.keyboard("{ArrowDown}{ArrowDown}{ArrowDown}");           // SY -> SA -> AE -> (EG disabled) JO
    expect(input().getAttribute("aria-activedescendant")).toBe(screen.getByRole("option", { name: /Jordan/ }).id);
    await userEvent.keyboard("{Home}");
    expect(input().getAttribute("aria-activedescendant")).toBe(screen.getByRole("option", { name: /Syria/ }).id);
    await userEvent.keyboard("{End}");
    expect(input().getAttribute("aria-activedescendant")).toBe(screen.getByRole("option", { name: /Jordan/ }).id);
    await userEvent.keyboard("{Enter}");
    expect(onChange).toHaveBeenCalledWith("JO");
    expect(screen.getByTestId("out").textContent).toBe("");                    // Enter picked, did not submit
    expect(input().value).toBe("JO — Jordan");
    expect(input()).toHaveAttribute("aria-expanded", "false");
    await userEvent.keyboard("{Enter}");                                       // closed: Enter submits as usual
    expect(screen.getByTestId("out").textContent).toBe("submitted");
  });

  it("never selects a disabled option by click", async () => {
    const onChange = vi.fn();
    render(<Host onChange={onChange} />);
    await userEvent.click(input());
    await userEvent.click(screen.getByRole("option", { name: /Egypt/ }));
    expect(onChange).not.toHaveBeenCalled();
  });

  it("does not commit free text: Escape, Tab and blur restore the selection", async () => {
    const onChange = vi.fn();
    render(<Host initial="SY" onChange={onChange} />);
    expect(input().value).toBe("SY — Syria");
    await userEvent.click(input());
    await userEvent.keyboard("Narnia");
    expect(input().value).toBe("Narnia");
    await userEvent.keyboard("{Escape}");
    expect(input().value).toBe("SY — Syria");
    await userEvent.keyboard("{Enter}");
    await userEvent.click(input());
    await userEvent.keyboard("Jor{Tab}");                                      // Tab does not choose the highlighted option
    expect(input().value).toBe("SY — Syria");
    await userEvent.click(input());
    await userEvent.keyboard("Atlantis");
    await userEvent.keyboard("{Enter}");                                       // nothing matches: nothing is committed
    expect(input().value).toBe("Atlantis");
    await userEvent.tab();
    expect(input().value).toBe("SY — Syria");
    expect(onChange).not.toHaveBeenCalled();
  });

  it("Escape closes only the list and does not reach an enclosing key handler", async () => {
    const outer = vi.fn();
    render(<div onKeyDown={(e) => outer(e.key)}><Host /></div>);
    await userEvent.click(input());
    await userEvent.keyboard("{Escape}");
    expect(outer).not.toHaveBeenCalledWith("Escape");
    await userEvent.keyboard("{Escape}");                                       // closed: Escape passes through
    expect(outer).toHaveBeenCalledWith("Escape");
  });

  it("clearable fields can be cleared with the button; others have none", async () => {
    const onChange = vi.fn();
    const { unmount } = render(<Host initial="SA" clearable onChange={onChange} />);
    await userEvent.click(screen.getByRole("button", { name: "Clear selection" }));
    expect(onChange).toHaveBeenCalledWith("");
    expect(input().value).toBe("");
    unmount();
    render(<Host initial="SA" />);
    expect(screen.queryByRole("button", { name: "Clear selection" })).toBeNull();
  });

  it("shows a neutral text, never the raw value, for a value that is not among the options", () => {
    render(<Host initial="XX" />);
    expect(input().value).toBe("(selected record not shown)");
  });

  it("a disabled combobox cannot be opened", async () => {
    render(<Host disabled />);
    expect(input()).toBeDisabled();
    await userEvent.click(input());
    expect(screen.queryAllByRole("option")).toHaveLength(0);
  });

  it("announces the result count politely", async () => {
    render(<Host />);
    await userEvent.click(input());
    await userEvent.keyboard("ar");
    await waitFor(() => expect(screen.getByRole("status")).toHaveTextContent(/\d+ results/));
  });
});

describe("Combobox (Arabic, RTL)", () => {
  beforeEach(() => localStorage.clear());
  const ar: ComboboxOption[] = countries.map((c) => ({ ...c, label: c.labelAr as string }));

  it("filters Arabic labels with hamza/diacritic variants, Arabic-Indic digits and English or code input", async () => {
    const accounts: ComboboxOption[] = [
      { value: "1", code: "1101", label: "الصندوق", labelEn: "Cash" },
      { value: "2", code: "1102", label: "أوراق قبض", labelEn: "Notes receivable" },
    ];
    render(<Host options={accounts} locale="ar" />);
    await userEvent.click(input());
    await userEvent.keyboard("١١٠٢");                              // Arabic-Indic digits match the Latin code
    expect(optionTexts()).toEqual(["1102أوراق قبض"]);
    await userEvent.clear(input());
    await userEvent.keyboard("اوراق");                             // no hamza
    expect(optionTexts()).toEqual(["1102أوراق قبض"]);
    await userEvent.clear(input());
    await userEvent.keyboard("cash");
    expect(optionTexts()).toEqual(["1101الصندوق"]);
  });

  it("renders in an RTL document, inherits the page direction and works with the keyboard", async () => {
    const onChange = vi.fn();
    render(<Host options={ar} locale="ar" onChange={onChange} />);
    expect(document.documentElement.dir).toBe("rtl");
    // No dir="auto" on the input: it would resolve an empty (placeholder) input to LTR and put the caret space on the wrong side.
    expect(input()).not.toHaveAttribute("dir");
    expect(getComputedStyle(input()).direction).toBe("rtl");
    await userEvent.click(input());
    await userEvent.keyboard("الاردن{Enter}");
    expect(onChange).toHaveBeenCalledWith("JO");
    expect(input().value).toBe("JO — الأردن");
    expect(screen.getByRole("button", { name: "إظهار الخيارات" })).toBeInTheDocument();
  });
});

describe("Combobox accessibility and ranking details", () => {
  beforeEach(() => localStorage.clear());

  it("names the listbox from the visible label, keeps 'no matches' outside the listbox, and does not open on Tab focus", async () => {
    render(<Host />);
    await userEvent.tab();
    expect(input()).toHaveFocus();
    expect(input()).toHaveAttribute("aria-expanded", "false");                 // focus alone does not open the list
    await userEvent.keyboard("Jor");
    expect(screen.getByRole("listbox", { name: "Country" })).toBeInTheDocument();
    await userEvent.clear(input());
    await userEvent.keyboard("zzzz");
    const empty = document.querySelector(".combobox-empty") as HTMLElement;
    expect(empty).toHaveTextContent("No matches.");
    expect(screen.getByRole("listbox", { hidden: true })).not.toContainElement(empty);
  });

  it("ranks an exact code above other code-prefix matches", async () => {
    const opts: ComboboxOption[] = [
      { value: "a", code: "11", label: "Current assets" }, { value: "b", code: "1", label: "Assets" }, { value: "c", code: "110", label: "Cash" },
    ];
    render(<Host options={opts} />);
    await userEvent.click(input());
    await userEvent.keyboard("1");
    expect(optionTexts()).toEqual(["1Assets", "11Current assets", "110Cash"]);
  });

  it("folds Persian yeh and keheh", () => {
    expect(normalizeSearch("کتاب")).toBe(normalizeSearch("كتاب"));
    expect(normalizeSearch("ایران")).toBe(normalizeSearch("ايران"));
  });
});

describe("Combobox large lists", () => {
  beforeEach(() => localStorage.clear());
  const big = (n: number): ComboboxOption[] => Array.from({ length: n }, (_, i) => ({ value: `v${i}`, code: String(1000 + i), label: `Account ${i}` }));

  it("renders only a window of rows, keeps correct aria-setsize, and still filters and selects everything", async () => {
    const onChange = vi.fn();
    render(<Host options={big(5000)} onChange={onChange} />);
    await userEvent.click(input());
    const rendered = screen.getAllByRole("option");
    expect(rendered.length).toBeLessThan(WINDOW_THRESHOLD);
    expect(rendered[0]).toHaveAttribute("aria-setsize", "5000");
    expect(rendered[0]).toHaveAttribute("aria-posinset", "1");
    const t0 = performance.now();
    await userEvent.keyboard("5999");
    const elapsed = performance.now() - t0;
    await waitFor(() => expect(optionTexts()).toEqual(["5999Account 4999"]));
    expect(elapsed).toBeLessThan(5000);                                            // sanity bound only, not a benchmark
    await userEvent.keyboard("{Enter}");
    expect(onChange).toHaveBeenCalledWith("v4999");
  });

  it("Enter pressed before the debounce elapses picks from the fresh filter, never a stale row", async () => {
    const onChange = vi.fn();
    render(<Host options={big(2000)} onChange={onChange} />);
    await userEvent.click(input());
    await userEvent.keyboard("2999{Enter}");                                   // no waiting: the 80 ms filter has not run yet
    expect(onChange).toHaveBeenCalledTimes(1);
    expect(onChange).toHaveBeenCalledWith("v1999");
  });

  it("ArrowDown before the debounce elapses flushes the filter and does not move over a stale list", async () => {
    const onChange = vi.fn();
    render(<Host options={big(2000)} onChange={onChange} />);
    await userEvent.click(input());
    await userEvent.keyboard("2999{ArrowDown}");
    expect(optionTexts()).toEqual(["2999Account 1999"]);
    await userEvent.keyboard("{Enter}");
    expect(onChange).toHaveBeenCalledWith("v1999");
  });

  it("End jumps to the last row of a windowed list", async () => {
    const onChange = vi.fn();
    render(<Host options={big(2000)} onChange={onChange} />);
    await userEvent.click(input());
    await userEvent.keyboard("{End}{Enter}");
    expect(onChange).toHaveBeenCalledWith("v1999");
  });
});

describe("Combobox list placement (PR 498 review H1)", () => {
  it("the open list is placed in the viewport from the field's rectangle, below it, so a clipping ancestor cannot cut it", async () => {
    const rect = (top: number, bottom: number) => ({ top, bottom, left: 40, right: 340, width: 300, height: bottom - top, x: 40, y: top, toJSON: () => ({}) }) as DOMRect;
    const spy = vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockImplementation(function (this: HTMLElement) { return this.classList.contains("combobox-control") ? rect(100, 138) : rect(0, 0); });
    try {
      render(<div style={{ overflow: "auto", height: 20 }}><Host /></div>);
      await userEvent.click(input());
      const list = screen.getByRole("listbox");
      expect(list.style.position).toBe("fixed");
      expect(list.style.top).toBe("142px");                       // field bottom + 4
      expect(list.style.left).toBe("40px");
      expect(list.style.width).toBe("300px");                     // as wide as the field (it is wider than the minimum readable width)
      expect(parseFloat(list.style.maxHeight)).toBeGreaterThan(90);
    } finally { spy.mockRestore(); }
  });

  it("opens above the field when there is clearly more room above", async () => {
    const rect = (top: number, bottom: number) => ({ top, bottom, left: 10, right: 310, width: 300, height: bottom - top, x: 10, y: top, toJSON: () => ({}) }) as DOMRect;
    Object.defineProperty(window, "innerHeight", { value: 600, configurable: true });
    const spy = vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockImplementation(function (this: HTMLElement) { return this.classList.contains("combobox-control") ? rect(520, 558) : rect(0, 0); });
    try {
      render(<Host />);
      await userEvent.click(input());
      const list = screen.getByRole("listbox");
      expect(list.style.bottom).toBe("84px");                     // viewport height - field top + 4
      expect(list.style.top).toBe("");
    } finally { spy.mockRestore(); }
  });

  it("a narrow field (a line picker in a table) gets a list wide enough to read, kept inside the window", async () => {
    const rect = { top: 100, bottom: 138, left: 300, right: 360, width: 60, height: 38, x: 300, y: 100, toJSON: () => ({}) } as DOMRect;
    Object.defineProperty(window, "innerWidth", { value: 390, configurable: true });
    Object.defineProperty(window, "innerHeight", { value: 800, configurable: true });
    const spy = vi.spyOn(HTMLElement.prototype, "getBoundingClientRect").mockImplementation(function (this: HTMLElement) { return this.classList.contains("combobox-control") ? rect : ({ top: 0, bottom: 0, left: 0, right: 0, width: 0, height: 0, x: 0, y: 0, toJSON: () => ({}) } as DOMRect); });
    try {
      render(<Host />);
      await userEvent.click(input());
      const list = screen.getByRole("listbox");
      expect(parseFloat(list.style.width)).toBe(288);
      const left = parseFloat(list.style.left);
      expect(left).toBeGreaterThanOrEqual(8);
      expect(left + 288).toBeLessThanOrEqual(390 - 8);           // 300 + 288 would overflow: clamped
    } finally { spy.mockRestore(); }
  });
});

describe("Combobox long options wrap (no ellipsis) in a normal list", () => {
  it("a normal list is not windowed, so options may wrap; a windowed list is marked and keeps one line", async () => {
    render(<Host />);
    await userEvent.click(input());
    expect(screen.getByRole("listbox").className).not.toContain("is-windowed");
    document.body.innerHTML = "";
    const many: ComboboxOption[] = Array.from({ length: WINDOW_THRESHOLD + 5 }, (_, i) => ({ value: `v${i}`, label: `Item ${i}`, code: `C${i}` }));
    render(<Host options={many} />);
    await userEvent.click(input());
    expect(screen.getByRole("listbox").className).toContain("is-windowed");
  });
});

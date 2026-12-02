import { describe, expect, it } from "vitest";
import {
  currencyDecimals, DEFAULT_FORMAT, formatAmountText, formatCountText, formatMoneyText, formatPercentText, formatQuantityText, formatRateText, formatUnitCostText, MINUS,
} from "./format";

/** Number-formatting policy (docs/NUMBER-FORMATTING-POLICY.md, owner decision 2026-12-02 section 5): display only, exact text, never rounded. */
const en = DEFAULT_FORMAT;
const ar = { ...DEFAULT_FORMAT, numeralSystem: "arabic-indic" };
const AR_DIGITS = "٠١٢٣٤٥٦٧٨٩";
const latin = (s: string) => s.replace(/[٠-٩]/g, (c) => String(AR_DIGITS.indexOf(c)));
/** Reads a displayed number back to its exact decimal text (grouping removed, real minus restored, Arabic-Indic digits to Latin). */
const parseBack = (s: string) => latin(s).replace(/,/g, "").replace(MINUS, "-").replace(/%$/, "");
/** Exact decimal equality of two decimal texts (no floats): sign, integer part and fraction without trailing zeros. */
function sameValue(a: string, b: string): boolean {
  const n = (x: string) => {
    const m = /^(-)?(\d+)(?:\.(\d+))?$/.exec(x)!;
    const int = m[2]!.replace(/^0+(?=\d)/, ""), frac = (m[3] ?? "").replace(/0+$/, "");
    return (int === "0" && frac === "" ? "" : m[1] ?? "") + int + (frac ? "." + frac : "");
  };
  return n(a) === n(b);
}

describe("money: currency decimals, exact, never rounded", () => {
  it("shows the currency's minor units (JOD 3, SYP/USD 2, JPY 0) from the 4-decimal API text", () => {
    expect(formatMoneyText("125.5000", en, "JOD")).toBe("125.500");
    expect(formatMoneyText("1500.0000", en, "JOD")).toBe("1,500.000");
    expect(formatMoneyText("100.0000", en, "USD")).toBe("100.00");
    expect(formatMoneyText("100.0000", en, "JPY")).toBe("100");
    expect(formatMoneyText("7", en, "JOD")).toBe("7.000");
  });
  it("the configured minorUnits of the company currency win over the ISO table; an invalid one is ignored", () => {
    expect(formatMoneyText("1.5", en, { code: "USD", minorUnits: 3 })).toBe("1.500");
    expect(currencyDecimals("USD", 3)).toBe(3);
    expect(currencyDecimals("JOD", null)).toBe(3);
    expect(currencyDecimals("JOD", 99)).toBe(3);
    expect(currencyDecimals(undefined)).toBe(2);
  });
  it("never drops a non-zero digit (no rounding), even beyond the minor units", () => {
    expect(formatMoneyText("0.1234", en, "JOD")).toBe("0.1234");
    expect(formatMoneyText("10.0001", en, "USD")).toBe("10.0001");
    expect(formatMoneyText("0.0005", en, "JPY")).toBe("0.0005");
  });
  it("rounding boundaries are shown, not applied", () => {
    for (const v of ["0.005", "0.015", "0.995", "1.0049", "2.5", "0.0049"]) expect(sameValue(parseBack(formatMoneyText(v, en, "USD")), v)).toBe(true);
  });
  it("zero: no sign, padded; negative: real minus; negative zero has no sign", () => {
    expect(formatMoneyText("0.0000", en, "JOD")).toBe("0.000");
    expect(formatMoneyText("-0.0000", en, "JOD")).toBe("0.000");
    expect(formatMoneyText("-1250.5000", en, "JOD")).toBe(`${MINUS}1,250.500`);
    expect(formatMoneyText("-0.0001", en, "JOD")).toBe(`${MINUS}0.0001`);
  });
  it("huge values keep every digit (string based, no float)", () => {
    expect(formatMoneyText("999999999999999.9999", en, "USD")).toBe("999,999,999,999,999.9999");
    expect(formatMoneyText("123456789012345678901234567890.1200", en, "USD")).toBe("123,456,789,012,345,678,901,234,567,890.12");
    expect(formatMoneyText("9007199254740993", en, "JPY")).toBe("9,007,199,254,740,993");
  });
  it("Arabic-Indic numerals apply to digits only; the separators stay (current behaviour, open owner question Q-1)", () => {
    expect(formatMoneyText("-1234567.5000", ar, "JOD")).toBe(`${MINUS}١,٢٣٤,٥٦٧.٥٠٠`);
  });
  it("missing or non-numeric input: empty / unchanged, never invented", () => {
    expect(formatMoneyText(null, en, "JOD")).toBe("");
    expect(formatMoneyText(undefined, en, "JOD")).toBe("");
    expect(formatMoneyText("n/a", en, "JOD")).toBe("n/a");
    expect(formatMoneyText(Number.NaN, en, "JOD")).toBe("");
  });
  it("a JS number input is converted by its decimal text, including exponent forms", () => {
    expect(formatMoneyText(12.5, en, "USD")).toBe("12.50");
    expect(formatMoneyText(1e-7, en, "USD")).toBe("0.0000001");
    expect(formatMoneyText(1e21, en, "JPY")).toBe("1,000,000,000,000,000,000,000");
  });
  it("property: parsing the display back at the stored precision gives the stored value", () => {
    let seed = 12345;
    const rnd = (n: number) => { seed = (seed * 1103515245 + 12345) & 0x7fffffff; return seed % n; };
    for (let i = 0; i < 2000; i++) {
      const intLen = 1 + rnd(18), fracLen = rnd(7);
      let s = String(1 + rnd(9)); for (let k = 1; k < intLen; k++) s += rnd(10);
      if (fracLen) { s += "."; for (let k = 0; k < fracLen; k++) s += rnd(10); }
      if (rnd(3) === 0) s = "-" + s;
      for (const cur of ["JOD", "USD", "JPY"]) for (const f of [en, ar]) {
        const shown = formatMoneyText(s, f, cur);
        expect(sameValue(parseBack(shown), s), `${s} ${cur} -> ${shown}`).toBe(true);
      }
    }
  });
});

describe("quantity: unit-of-measure decimals; unknown precision shows all significant decimals", () => {
  it("pads to the unit's decimals and trims only zeros", () => {
    expect(formatQuantityText("5.0000", en, 3)).toBe("5.000");
    expect(formatQuantityText("5.5000", en, 0)).toBe("5.5");
    expect(formatQuantityText("1234.0000", en, 0)).toBe("1,234");
  });
  it("missing unit precision falls back to every significant decimal, never rounds", () => {
    expect(formatQuantityText("2.123456", en)).toBe("2.123456");
    expect(formatQuantityText("2.1000", en, null)).toBe("2.1");
    expect(formatQuantityText("2.0000", en, undefined)).toBe("2");
    expect(formatQuantityText("0.3333333333", en, 2)).toBe("0.3333333333");
  });
  it("negative and zero", () => {
    expect(formatQuantityText("-3.0", en, 2)).toBe(`${MINUS}3.00`);
    expect(formatQuantityText("0", en, 2)).toBe("0.00");
  });
});

describe("unit cost, exchange rate, percentage, count: independent precision", () => {
  it("unit cost keeps its own scale, independent of the currency", () => {
    expect(formatUnitCostText("12.345600", en)).toBe("12.3456");
    expect(formatUnitCostText("12.5", en)).toBe("12.50");
    expect(formatUnitCostText("12.5", en, 4)).toBe("12.5000");
    expect(formatUnitCostText("0.0000019", en, 2)).toBe("0.0000019");
  });
  it("exchange rate: the server digits exactly (never trimmed or rounded)", () => {
    expect(formatRateText("0.7100000000", en)).toBe("0.7100000000");
    expect(formatRateText("1.0000000000", en)).toBe("1.0000000000");
    expect(formatRateText("3500.1234567891", en)).toBe("3,500.1234567891");
    expect(formatRateText("3500", en)).toBe("3,500");
    expect(formatRateText("0.7100000000", ar)).toBe("٠.٧١٠٠٠٠٠٠٠٠");
  });
  it("percentage: significant decimals, then %", () => {
    expect(formatPercentText("12.5000", en)).toBe("12.5%");
    expect(formatPercentText("100.0000", en)).toBe("100%");
    expect(formatPercentText(15, en)).toBe("15%");
    expect(formatPercentText("5", en, 2)).toBe("5.00%");
    expect(formatPercentText("0.0625", en)).toBe("0.0625%");
    expect(formatPercentText("abc", en)).toBe("abc");
  });
  it("count: whole number with thousands separators", () => {
    expect(formatCountText(1234567, en)).toBe("1,234,567");
    expect(formatCountText("0", en)).toBe("0");
    expect(formatCountText(-42, en)).toBe(`${MINUS}42`);
    expect(formatCountText(1234567, ar)).toBe("١,٢٣٤,٥٦٧");
    expect(formatCountText("12.50", en)).toBe("12.5");
  });
});

describe("amount text engine (existing contract preserved)", () => {
  it("formatAmountText still trims to minDecimals and never drops a non-zero digit", () => {
    expect(formatAmountText("1500.000", en, 3)).toBe("1,500.000");
    expect(formatAmountText("12.3456", en, 2)).toBe("12.3456");
    expect(formatAmountText("7", en, 0)).toBe("7");
  });
});

/** Guard (docs/NUMBER-FORMATTING-POLICY.md section 8): no new private number formatting. The central module and the migrated screens are clean; the allow-list below only SHRINKS. */
describe("guard: private number formatting is flagged", () => {
  const sources = import.meta.glob<string>(["./**/*.{ts,tsx}", "!./**/*.test.{ts,tsx}", "!./format.ts"], { query: "?raw", import: "default", eager: true });
  const PATTERN = /\.toLocaleString\(|\.toFixed\(|Intl\.NumberFormat/;
  /** Files that still use a private formatter or a date `toLocaleString`, with the slice that migrates them. NEVER add an entry; remove it when the file is migrated. */
  const ALLOW: Record<string, string> = {
    "./numberInput.ts": "input parsing (toFixed precision check), stays",
    "./pages/Security.tsx": "date toLocaleString (date policy)",
    "./pages/MfaPolicy.tsx": "date toLocaleString (date policy)",
    "./pages/ExchangeRates.tsx": "date toLocaleString (date policy)",
    "./pages/AttachmentsPanel.tsx": "file size (slice 3)",
    "./pages/StockDocuments.tsx": "slice 2 (stock documents)",
    "./pages/NegativeStock.tsx": "slice 2",
    "./pages/NegativeExceptionPanel.tsx": "slice 2",
    "./pages/StockAdjustmentPanel.tsx": "slice 2",
    "./pages/StockBalances.tsx": "slice 2",
    "./pages/Stocktakes.tsx": "slice 2",
    "./pages/CommercialDocuments.tsx": "slice 2 (commercial documents)",
    "./widgets/LowStockWidget.tsx": "slice 2",
  };
  const offenders = Object.entries(sources).filter(([, text]) => PATTERN.test(text)).map(([file]) => file).sort();

  it("discovers the sources (guards against a glob that matches nothing)", () => {
    expect(Object.keys(sources).length).toBeGreaterThan(100);
  });
  it("no file outside the central module and the allow-list formats numbers privately", () => {
    expect(offenders.filter((f) => !(f in ALLOW))).toEqual([]);
  });
  it("the allow-list only shrinks: every entry still has a match, and it never grows", () => {
    expect(Object.keys(ALLOW).filter((f) => !offenders.includes(f))).toEqual([]);
    expect(Object.keys(ALLOW).length).toBeLessThanOrEqual(13);
  });
  it("the migrated screens (journal, trial balance and account statement) are clean", () => {
    for (const f of ["./pages/Journal.tsx", "./pages/LedgerReports.tsx", "./pages/FinancialStatements.tsx", "./reportComponents.tsx"]) expect(offenders).not.toContain(f);
  });
});

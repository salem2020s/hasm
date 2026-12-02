import { describe, expect, it } from "vitest";
import {
  commercialMinDecimals, currencyDecimals, DEFAULT_FORMAT, formatCommercialMoneyText, resolveCommercialScales, expandExponent, formatAmountText, formatCountText, formatMoneyText, formatPercentText, formatQuantityText, formatRateText, formatUnitCostText, MINUS, multiplyDecimalText, sumDecimalText,
} from "./format";
import { stockCost, stockQty } from "./pages/inventoryCommon";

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

describe("JS number input: exponent forms are expanded as text, never rounded (M2)", () => {
  it("expands by string manipulation, keeping every digit", () => {
    expect(expandExponent("1e-21")).toBe("0.000000000000000000001");
    expect(expandExponent("1.5e-25")).toBe("0.00000000000000000000000015");
    expect(expandExponent("6.737725442511079e-7")).toBe("0.0000006737725442511079");
    expect(expandExponent("1e+21")).toBe("1000000000000000000000");
    expect(expandExponent("-1.2345e+25")).toBe("-12345000000000000000000000");
    expect(expandExponent("5e-324")).toBe("0." + "0".repeat(323) + "5");
    expect(expandExponent("123.45")).toBe("123.45");
  });
  it("property: every random double reads back to the exact shortest decimal text of the number", () => {
    let seed = 987654321;
    const rnd = () => { seed = (seed * 1103515245 + 12345) & 0x7fffffff; return seed / 0x7fffffff; };
    const samples: number[] = [Number.MIN_VALUE, 5e-324, 2.2250738585072014e-308, Number.MAX_VALUE, -Number.MAX_VALUE, 1e21, 1e-7, 1e-21, 6.737725442511079e-7, 123456789012345680000];
    for (let i = 0; i < 20000; i++) samples.push((rnd() < 0.5 ? -1 : 1) * rnd() * 10 ** Math.floor((rnd() - 0.5) * 640));
    for (const v of samples) {
      if (!Number.isFinite(v)) continue;
      const plain = expandExponent(String(v));
      expect(/e/i.test(plain), String(v)).toBe(false);
      // exact: the plain text parses back to the very same double, and no digit of the shortest text was lost
      expect(Number(plain), String(v)).toBe(v);
      const shown = formatRateText(v, en); // class with no trimming/padding: the digits are exactly the plain text
      expect(parseBack(shown).replace(/^-0$/, "0")).toBe(plain.replace(/^-(0\.?0*)$/, "0"));
    }
  });
});

describe("precision arguments are bounded (L1) and null is consistent (L6)", () => {
  it("never throws and falls back for Infinity, huge, negative or fractional precision", () => {
    for (const bad of [Infinity, -Infinity, 1e9, -1, 1.5, Number.NaN, 7]) {
      expect(() => formatQuantityText("1.5", en, bad)).not.toThrow();
      expect(formatQuantityText("1.5", en, bad)).toBe("1.5");
      expect(formatUnitCostText("1.5", en, bad)).toBe("1.50");
      expect(formatPercentText("1.5", en, bad)).toBe("1.5%");
      expect(formatAmountText("1.5", en, bad)).toBe("1.50");
    }
  });
  it("formatAmountText returns empty text for null or undefined, like the typed functions", () => {
    expect(formatAmountText(null, en)).toBe("");
    expect(formatAmountText(undefined, en, 3)).toBe("");
  });
});

/** Guard (docs/NUMBER-FORMATTING-POLICY.md section 3): no new private number formatting. The central module and the migrated screens are clean; the allow-lists below only SHRINK. */
describe("guard: private number formatting is flagged", () => {
  const sources = import.meta.glob<string>(["./**/*.{ts,tsx}", "!./**/*.test.{ts,tsx}", "!./format.ts"], { query: "?raw", import: "default", eager: true });
  const count = (text: string, re: RegExp) => (text.match(re) ?? []).length;
  const PRIVATE = /\.toLocaleString\(|\.toFixed\(|\.toPrecision\(|Intl\.NumberFormat/g;
  const LEGACY = /\bformat(?:Money|Number)\(/g; // the legacy float-based functions: removed in slice 3, forbidden everywhere
  /** Files that still use a private formatter or a date `toLocaleString`: the EXACT number of occurrences and the slice that migrates them. NEVER add an entry or raise a count; lower it or remove the entry as a file is migrated. */
  const ALLOW: Record<string, [number, string]> = {
    "./numberInput.ts": [1, "input parsing (toFixed precision check), stays"],
    "./pages/Security.tsx": [1, "date toLocaleString (date policy)"],
    "./pages/MfaPolicy.tsx": [1, "date toLocaleString (date policy)"],
    "./pages/ExchangeRates.tsx": [1, "date toLocaleString (date policy)"],
    "./pages/Stocktakes.tsx": [1, "input parsing (parseCount toFixed precision check), stays"],
  };
  const found = Object.entries(sources).map(([file, text]) => [file, count(text, PRIVATE), count(text, LEGACY)] as const);
  const offenders = found.filter(([, n]) => n > 0).map(([file]) => file).sort();

  it("discovers the sources (guards against a glob that matches nothing)", () => {
    expect(Object.keys(sources).length).toBeGreaterThan(100);
  });
  it("no file outside the central module and the allow-list formats numbers privately", () => {
    expect(offenders.filter((f) => !(f in ALLOW))).toEqual([]);
  });
  it("the allow-list only shrinks: counts match exactly (a new use inside a listed file fails), no stale entry, never more than 5 files", () => {
    for (const [file, n] of found) if (file in ALLOW) expect(n, file).toBe(ALLOW[file]![0]);
    expect(Object.keys(ALLOW).filter((f) => !offenders.includes(f))).toEqual([]);
    expect(Object.keys(ALLOW).length).toBeLessThanOrEqual(5);
  });
  it("no file calls the legacy float-based formatMoney/formatNumber (removed)", () => {
    for (const [file, , n] of found) expect(n, file).toBe(0);
  });
  it("the migrated screens (journal, reports, information panel, cash documents, home, taxes, pricing, attachments, previews) are clean", () => {
    for (const f of ["./pages/Journal.tsx", "./pages/LedgerReports.tsx", "./pages/FinancialStatements.tsx", "./reportComponents.tsx", "./infoPanel/InfoPanel.tsx", "./pages/cashDocs.tsx", "./pages/Home.tsx", "./pages/Taxes.tsx", "./pages/Pricing.tsx", "./pages/CommercialDocuments.tsx", "./pages/AttachmentsPanel.tsx", "./previews/SalesInvoices.tsx", "./previews/Warehouses.tsx"]) expect(offenders).not.toContain(f);
  });
});

describe("exact decimal helpers for stock previews (no float arithmetic)", () => {
  it("multiplies exactly", () => {
    expect(multiplyDecimalText(0.1, 3)).toBe("0.3");
    expect(multiplyDecimalText("2.5", "0.001")).toBe("0.0025");
    expect(multiplyDecimalText("1234567890123.5", 2)).toBe("2469135780247");
    expect(multiplyDecimalText(3, -1)).toBe("-3");
    expect(multiplyDecimalText("x", 2)).toBeNull();
  });
  it("sums exactly, null on any invalid entry", () => {
    expect(sumDecimalText(["0.1", "0.2"])).toBe("0.3");
    expect(sumDecimalText(["0.1", null])).toBeNull();
    expect(sumDecimalText(["0.1", "x"])).toBeNull();
    expect(sumDecimalText([0.3, "-0.1"])).toBe("0.2");
    expect(sumDecimalText([])).toBe("0");
    expect(sumDecimalText(["1.5", "-1.5"])).toBe("0");
  });
  it("stock quantity and cost display through the engine (grouping, minus, numerals)", () => {
    expect(stockQty(1234.5, DEFAULT_FORMAT)).toBe("1,234.5");
    expect(stockQty(5, DEFAULT_FORMAT, 3)).toBe("5.000");
    expect(stockQty(-2.5, DEFAULT_FORMAT)).toBe(MINUS + "2.5");
    expect(stockQty(null, DEFAULT_FORMAT)).toBe("—");
    expect(stockCost(1234.5, DEFAULT_FORMAT)).toBe("1,234.50");
    expect(stockCost("12.345600", DEFAULT_FORMAT)).toBe("12.3456");
    expect(stockCost(1234.5, { ...DEFAULT_FORMAT, numeralSystem: "arabic-indic" })).toBe("١,٢٣٤.٥٠");
  });
});

describe("commercial document money (owner decision Q-2a, D-352): max(currency minor units, policy scale), display only", () => {
  const JOD = { code: "JOD", minorUnits: 3 }, USD = { code: "USD", minorUnits: 2 };
  it("uses the larger of the two: currency 3 vs policy 2, and currency 2 vs policy 4", () => {
    expect(commercialMinDecimals(JOD, 2)).toBe(3);
    expect(commercialMinDecimals(USD, 4)).toBe(4);
    expect(formatCommercialMoneyText("125.5", en, JOD, 2)).toBe("125.500");
    expect(formatCommercialMoneyText("125.5", en, USD, 4)).toBe("125.5000");
    expect(formatCommercialMoneyText("1234.5", en, { code: "JPY" }, 0)).toBe("1,234.5");   // JPY 0, policy 0: the significant digit stays
    expect(formatCommercialMoneyText("100", en, { code: "JPY" }, 3)).toBe("100.000");
  });
  it("falls back to the currency alone when the policy scale is unknown, and to the ISO table when the currency has no configured units", () => {
    expect(commercialMinDecimals(JOD, undefined)).toBe(3);
    expect(commercialMinDecimals(USD, null)).toBe(2);
    expect(commercialMinDecimals(USD, 99)).toBe(2);   // an unsafe scale is ignored, never trusted
    expect(commercialMinDecimals({ code: "KWD" }, 2)).toBe(3);
    expect(commercialMinDecimals("USD", 1)).toBe(2);
    expect(commercialMinDecimals(null, undefined)).toBe(2);
    expect(commercialMinDecimals({ code: "USD", minorUnits: 3 }, 2)).toBe(3);   // the configured units win over the ISO table
  });
  it("never rounds and never drops a significant stored digit, whatever the minimum is", () => {
    expect(formatCommercialMoneyText("12.34567", en, USD, 2)).toBe("12.34567");
    expect(formatCommercialMoneyText("0.000001", en, JOD, 3)).toBe("0.000001");
    expect(formatCommercialMoneyText("999999999999999.1234567", en, USD, 2)).toBe("999,999,999,999,999.1234567");
    expect(formatCommercialMoneyText("23.2000", en, USD, 4)).toBe("23.2000");
    expect(formatCommercialMoneyText("23.2000", en, USD, 2)).toBe("23.20");   // only trailing zeros beyond the minimum go
    expect(formatCommercialMoneyText("-1500", en, JOD, 2)).toBe(`${MINUS}1,500.000`);
    expect(formatCommercialMoneyText("-0.000", en, JOD, 2)).toBe("0.000");
    expect(formatCommercialMoneyText("x", en, JOD, 2)).toBe("x");
    expect(formatCommercialMoneyText(null, en, JOD, 2)).toBe("");
  });
  it("is exact text for a JS number from the API (shortest decimal text, no float formatting) and follows the numeral preference", () => {
    expect(formatCommercialMoneyText(23.2, en, JOD, 2)).toBe("23.200");
    expect(formatCommercialMoneyText(0.1 + 0.2, en, USD, 2)).toBe("0.30000000000000004");   // a value already inexact is shown as received, never silently rounded
    expect(formatCommercialMoneyText("1234.5", ar, JOD, 4)).toBe("١,٢٣٤.٥٠٠٠");
  });
  it("parsing the shown text back at the stored precision gives the stored value", () => {
    for (const [v, c, p] of [["125.5", JOD, 2], ["7", USD, 4], ["12.34567", USD, 2], ["-0.5", JOD, 0]] as const) {
      expect(sameValue(parseBack(formatCommercialMoneyText(v, en, c, p)), v)).toBe(true);
    }
  });
  it("takes the SEALED snapshot scale first, per scale, else the current policy, else nothing", () => {
    expect(resolveCommercialScales({ moneyDecimals: 4 }, { moneyDecimals: 2, taxMoneyDecimals: 3, priceDecimals: 5 })).toEqual({ moneyDecimals: 4, taxMoneyDecimals: 3, priceDecimals: 5 });
    expect(resolveCommercialScales({ moneyDecimals: 0, taxMoneyDecimals: 1 }, { moneyDecimals: 2, taxMoneyDecimals: 3 })).toEqual({ moneyDecimals: 0, taxMoneyDecimals: 1, priceDecimals: null });
    expect(resolveCommercialScales(undefined, { moneyDecimals: 2 })).toEqual({ moneyDecimals: 2, taxMoneyDecimals: null, priceDecimals: null });
    expect(resolveCommercialScales(null, null)).toEqual({ moneyDecimals: null, taxMoneyDecimals: null, priceDecimals: null });
    expect(resolveCommercialScales({ moneyDecimals: 99 }, { moneyDecimals: 2 }).moneyDecimals).toBe(2);   // an unsafe snapshot value is not used
    // the snapshot, not the current policy, decides the historical document: sealed 4 vs current 2 on a USD document
    const sealed = resolveCommercialScales({ moneyDecimals: 4 }, { moneyDecimals: 2 });
    expect(formatCommercialMoneyText("10", en, USD, sealed.moneyDecimals)).toBe("10.0000");
    const nowOnly = resolveCommercialScales(undefined, { moneyDecimals: 2 });
    expect(formatCommercialMoneyText("10", en, USD, nowOnly.moneyDecimals)).toBe("10.00");
  });
});

import { describe, expect, it } from "vitest";
import { DEFAULT_FORMAT, formatAmountText, formatDate, formatDateOnly, formatDateTime, formatMoney, formatNumber, isoMinorUnits, isZeroAmount } from "./format";

const iso = "2026-03-09T21:05:00Z";

describe("formatDateTime", () => {
  it("honours the three supported date formats", () => {
    expect(formatDateTime(iso, { ...DEFAULT_FORMAT, dateFormat: "yyyy-MM-dd" })).toBe("2026-03-09 21:05");
    expect(formatDateTime(iso, { ...DEFAULT_FORMAT, dateFormat: "dd/MM/yyyy" })).toBe("09/03/2026 21:05");
    expect(formatDateTime(iso, { ...DEFAULT_FORMAT, dateFormat: "MM/dd/yyyy" })).toBe("03/09/2026 21:05");
  });

  it("shows UTC when no business time zone is set, never the browser zone", () => {
    expect(formatDateTime(iso, DEFAULT_FORMAT)).toBe("2026-03-09 21:05");
  });

  it("converts to the company time zone (date may roll over)", () => {
    expect(formatDateTime(iso, { ...DEFAULT_FORMAT, timeZone: "Asia/Damascus" })).toBe("2026-03-10 00:05");
    expect(formatDateTime("2026-01-01T00:00:00Z", DEFAULT_FORMAT)).toBe("2026-01-01 00:00"); // midnight is 00, never 24
  });

  it("applies the numeral system and falls back safely on bad input", () => {
    expect(formatDateTime(iso, { ...DEFAULT_FORMAT, numeralSystem: "arabic-indic" })).toBe("٢٠٢٦-٠٣-٠٩ ٢١:٠٥");
    expect(formatDateTime(iso, { ...DEFAULT_FORMAT, timeZone: "Not/AZone" })).toBe("2026-03-09 21:05");
    expect(formatDateTime("garbage", DEFAULT_FORMAT)).toBe("garbage");
  });
});

describe("formatDate / formatNumber / formatMoney", () => {
  it("formats the date part only, in the company zone", () => {
    expect(formatDate("2026-03-09T21:05:00Z", { ...DEFAULT_FORMAT, dateFormat: "dd/MM/yyyy", timeZone: "Asia/Damascus" })).toBe("10/03/2026");
  });
  it("groups numbers and applies numerals without touching separators", () => {
    expect(formatNumber(47350000, DEFAULT_FORMAT)).toBe("47,350,000");
    expect(formatNumber(1234.5, DEFAULT_FORMAT, 2)).toBe("1,234.50");
    expect(formatNumber(1234.5, { numeralSystem: "arabic-indic" }, 2)).toBe("١,٢٣٤.٥٠");
    expect(formatNumber(NaN, DEFAULT_FORMAT)).toBe("");
  });
  it("shows money with minor-unit precision and the ISO code", () => {
    expect(formatMoney(12450, "SYP", DEFAULT_FORMAT)).toBe("12,450.00 SYP");
    expect(formatMoney(12450, "JPY", DEFAULT_FORMAT, 0)).toBe("12,450 JPY");
  });
});

describe("report amount and date-only formatting (QA-19)", () => {
  const latin = { numeralSystem: "latin" };
  it("groups thousands and pads to the minor units without dropping a non-zero digit", () => {
    expect(formatAmountText("1234567.5000", latin)).toBe("1,234,567.50");
    expect(formatAmountText("0.0000", latin)).toBe("0.00");
    expect(formatAmountText("300", latin)).toBe("300.00");
    expect(formatAmountText("12.3456", latin)).toBe("12.3456");
    expect(formatAmountText("12.3400", latin)).toBe("12.34");
    expect(formatAmountText("0.0001", latin)).toBe("0.0001");
    expect(formatAmountText("100.1250", latin, 3)).toBe("100.125");
    expect(formatAmountText("100.5000", latin, 3)).toBe("100.500");
    expect(formatAmountText("1500.0000", latin, 0)).toBe("1,500");
    expect(formatAmountText("1500.2500", latin, 0)).toBe("1,500.25");
    expect(formatAmountText("1234567890123456.7890", latin)).toBe("1,234,567,890,123,456.789");
  });
  it("shows a negative amount with a real minus and never a sign for zero", () => {
    expect(formatAmountText("-150.0000", latin)).toBe("−150.00");
    expect(formatAmountText("-1234.5", latin)).toBe("−1,234.50");
    expect(formatAmountText("-0.0000", latin)).toBe("0.00");
    expect(formatAmountText("+5.0000", latin)).toBe("5.00");
  });
  it("applies the company numerals and leaves non-decimal text alone", () => {
    expect(formatAmountText("1234.5", { numeralSystem: "arabic-indic" })).toBe("١,٢٣٤.٥٠");
    expect(formatAmountText("abc", latin)).toBe("abc");
    expect(formatAmountText("", latin)).toBe("");
  });
  it("detects zero amounts", () => {
    expect(isZeroAmount("0.0000")).toBe(true);
    expect(isZeroAmount("-0")).toBe(true);
    expect(isZeroAmount("")).toBe(true);
    expect(isZeroAmount(null)).toBe(true);
    expect(isZeroAmount("0.0001")).toBe(false);
    expect(isZeroAmount("-5")).toBe(false);
  });
  it("uses ISO minor units for the display precision", () => {
    expect(isoMinorUnits("JOD")).toBe(3);
    expect(isoMinorUnits("jpy")).toBe(0);
    expect(isoMinorUnits("SYP")).toBe(2);
    expect(isoMinorUnits(null)).toBe(2);
  });
  it("formats a calendar date in the company format without any time-zone shift", () => {
    expect(formatDateOnly("2026-03-09", { ...DEFAULT_FORMAT, dateFormat: "dd/MM/yyyy", timeZone: "America/Los_Angeles" })).toBe("09/03/2026");
    expect(formatDateOnly("2026-03-09", { ...DEFAULT_FORMAT, numeralSystem: "arabic-indic" })).toBe("٢٠٢٦-٠٣-٠٩");
    expect(formatDateOnly("n/a", DEFAULT_FORMAT)).toBe("n/a");
  });
});

import { describe, expect, it } from "vitest";
import { companyToday, DEFAULT_FORMAT, formatAmountText, formatDate, formatDateOnly, formatDateTime, formatCountText, formatFileSizeText, formatMoneyText, isoMinorUnits, isZeroAmount } from "./format";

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

describe("formatDate / formatCountText / formatMoneyText", () => {
  it("formats the date part only, in the company zone", () => {
    expect(formatDate("2026-03-09T21:05:00Z", { ...DEFAULT_FORMAT, dateFormat: "dd/MM/yyyy", timeZone: "Asia/Damascus" })).toBe("10/03/2026");
  });
  it("groups numbers and applies numerals without touching separators", () => {
    expect(formatCountText(47350000, DEFAULT_FORMAT)).toBe("47,350,000");
    expect(formatMoneyText(1234.5, DEFAULT_FORMAT, { minorUnits: 2 })).toBe("1,234.50");
    expect(formatMoneyText(1234.5, { numeralSystem: "arabic-indic" }, { minorUnits: 2 })).toBe("١,٢٣٤.٥٠");
    expect(formatCountText(NaN, DEFAULT_FORMAT)).toBe("");
  });
  it("shows money with minor-unit precision (the code is rendered separately)", () => {
    expect(formatMoneyText(12450, DEFAULT_FORMAT, "SYP")).toBe("12,450.00");
    expect(formatMoneyText(12450, DEFAULT_FORMAT, "JPY")).toBe("12,450");
  });
  it("formats file sizes with integer arithmetic, grouping and numerals", () => {
    expect(formatFileSizeText(0, DEFAULT_FORMAT)).toBe("0 B");
    expect(formatFileSizeText(1023, DEFAULT_FORMAT)).toBe("1,023 B");
    expect(formatFileSizeText(1024, DEFAULT_FORMAT)).toBe("1.0 KB");
    expect(formatFileSizeText(1536, DEFAULT_FORMAT)).toBe("1.5 KB");
    expect(formatFileSizeText(1024 * 1024 - 1, DEFAULT_FORMAT)).toBe("1,024.0 KB");
    expect(formatFileSizeText(5 * 1024 * 1024, DEFAULT_FORMAT)).toBe("5.0 MB");
    expect(formatFileSizeText(1500 * 1024 * 1024, { numeralSystem: "arabic-indic" })).toBe("١,٥٠٠.٠ MB");
    expect(formatFileSizeText(null, DEFAULT_FORMAT)).toBe("");
    expect(formatFileSizeText(-1, DEFAULT_FORMAT)).toBe("");
    expect(formatFileSizeText(1.5, DEFAULT_FORMAT)).toBe("");
    expect(formatFileSizeText(2 ** 60, DEFAULT_FORMAT)).toBe("");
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

describe("companyToday (A7-M1, D-278)", () => {
  const late = new Date("2026-12-17T22:30:00Z");
  it("is the company-zone calendar date: after midnight local while UTC is still the previous day", () => {
    expect(companyToday("Asia/Damascus", late)).toBe("2026-12-18");
    expect(companyToday("Asia/Damascus", new Date("2026-12-17T20:59:59Z"))).toBe("2026-12-17");
    expect(companyToday("Asia/Damascus", new Date("2026-12-17T21:00:00Z"))).toBe("2026-12-18");
  });
  it("is the UTC date for a null or unknown zone, and a western zone can be a day behind", () => {
    expect(companyToday(null, late)).toBe("2026-12-17");
    expect(companyToday("Not/AZone", late)).toBe("2026-12-17");
    expect(companyToday("America/Los_Angeles", new Date("2026-12-18T03:00:00Z"))).toBe("2026-12-17");
  });
  it("uses Latin digits and a zero-padded date, never 24:00 rollover errors", () => {
    expect(companyToday("UTC", new Date("2026-01-01T00:00:00Z"))).toBe("2026-01-01");
    expect(companyToday("Asia/Damascus", new Date("2026-02-28T21:30:00Z"))).toBe("2026-03-01");
  });
});

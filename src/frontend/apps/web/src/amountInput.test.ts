import { describe, expect, it } from "vitest";
import { amountErrorKey, formatAmount, isPositiveAmount, parseAmount, type AmountOptions } from "./amountInput";

const ok = (s: string, o?: AmountOptions) => { const r = parseAmount(s, o); return r.ok ? r.value : `ERR:${r.error}`; };

describe("parseAmount (decimal separator '.')", () => {
  it.each([
    ["10,000,000", "10000000"], ["10000000", "10000000"], ["1,234", "1234"], ["1,234.5", "1234.5"], ["125.500", "125.500"], ["0", "0"], ["0.0001", "0.0001"], [".5", "0.5"],
    ["1 234 567", "1234567"], ["1 234 567", "1234567"], ["  10,000,000.25 ", "10000000.25"], ["10,000,000 ", "10000000"], ["‎1,000‏", "1000"],
    ["١٠٬٠٠٠٬٠٠٠", "10000000"], ["١٢٥٫٥٠٠", "125.500"], ["۱۲۳٫۵", "123.5"], ["١٠,٠٠٠.٥", "10000.5"], ["007", "7"],
    ["1,000,000,000,000", "1000000000000"], ["999,999,999,999,999.9999", "999999999999999.9999"],
  ])("accepts %j", (input, expected) => expect(ok(input)).toBe(expected));

  it.each([
    ["", "empty"], ["   ", "empty"], ["abc", "invalid"], ["1e3", "invalid"], ["0x10", "invalid"], ["Infinity", "invalid"], ["+5", "invalid"], ["5-", "invalid"], ["5.", "invalid"], ["1.2.3", "invalid"],
    ["1.234,56", "invalid"], ["1.5,5", "invalid"], ["-5", "negative"], ["−5", "negative"], ["(5)", "negative"], ["(1,000.00)", "negative"],
    ["1,23", "grouping"], ["1,2345", "grouping"], ["12,34,567", "grouping"], ["1,000 000", "grouping"], ["0,123", "grouping"], [",123", "grouping"], ["1,,000", "grouping"],
    ["1.23456", "too_precise"], ["10,000.00001", "too_precise"], ["1,000,000,000,000,000", "too_large"], ["1234567890123456", "too_large"], ["12\t345", "invalid"], ["12\n345", "invalid"], ["12\u2028345", "invalid"], ["12\u3000345", "invalid"], ["\t12345", "invalid"], ["12345\n", "invalid"], ["12345\u3000", "invalid"], ["12345\u2028", "invalid"],
  ])("refuses %j as %s", (input, code) => expect(ok(input)).toBe(`ERR:${code}`));

  it("never rounds and never goes through floating point (huge and precise values stay exact)", () => {
    expect(ok("900719925474099.1234")).toBe("900719925474099.1234");
    expect(ok("0.1000")).toBe("0.1000");
    expect(ok("1.23456")).toBe("ERR:too_precise");
  });
  it("honors maxFraction and maxIntegerDigits", () => {
    expect(ok("1.234", { maxFraction: 2 })).toBe("ERR:too_precise");
    expect(ok("1.23", { maxFraction: 2 })).toBe("1.23");
    expect(ok("1000", { maxIntegerDigits: 3 })).toBe("ERR:too_large");
  });
});

describe("parseAmount (decimal separator ',')", () => {
  const o: AmountOptions = { decimalSeparator: "," };
  it.each([["1.234,5", "1234.5"], ["10.000.000", "10000000"], ["1,234", "1.234"], ["1,5", "1.5"], ["10 000,50", "10000.50"], ["١٢٫٥", "12.5"], ["١٠٬٠٠٠", "10000"]])("accepts %j", (i, e) => expect(ok(i, o)).toBe(e));
  it.each([["1,234.5", "invalid"], ["1.23", "grouping"], ["1,2,3", "invalid"]])("refuses %j", (i, c) => expect(ok(i, o)).toBe(`ERR:${c}`));
});

describe("isPositiveAmount / amountErrorKey", () => {
  it("detects zero", () => { expect(isPositiveAmount("0")).toBe(false); expect(isPositiveAmount("0.0000")).toBe(false); expect(isPositiveAmount("0.0001")).toBe(true); });
  it("maps every code to a key", () => { for (const c of ["empty", "invalid", "negative", "grouping", "too_precise", "too_large"] as const) expect(amountErrorKey(c)).toMatch(/^amt\.err\./); });
});

describe("formatAmount", () => {
  it("groups, pads and keeps extra digits", () => {
    expect(formatAmount("10000000")).toBe("10,000,000.00");
    expect(formatAmount("1234.5", { minFraction: 0 })).toBe("1,234.5");
    expect(formatAmount("125.500", { minFraction: 0 })).toBe("125.500");
    expect(formatAmount("0.12345", { minFraction: 2 })).toBe("0.12345");
    expect(formatAmount("123")).toBe("123.00");
    expect(formatAmount("9007199254740993", { minFraction: 0 })).toBe("9,007,199,254,740,993");
  });
  it("supports decimal comma and Arabic-Indic numerals, and every output parses back to the same value", () => {
    expect(formatAmount("1234.5", { decimalSeparator: "," })).toBe("1.234,50");
    expect(formatAmount("10000000.25", { numeralSystem: "arabic-indic" })).toBe("١٠٬٠٠٠٬٠٠٠٫٢٥");
    for (const v of ["0", "5", "999", "1000", "10000000.25", "123456.7891"]) {
      for (const o of [{}, { decimalSeparator: "," as const }, { numeralSystem: "arabic-indic" }]) {
        expect(ok(formatAmount(v, { ...o, minFraction: 0 }), o as AmountOptions)).toBe(v);
      }
    }
  });
});

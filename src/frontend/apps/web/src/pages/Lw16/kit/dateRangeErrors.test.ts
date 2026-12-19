import { describe, expect, it } from "vitest";
import { dateRangeErrors, isIsoDate } from "./reportSpec";

describe("M2/L1: date validation helpers", () => {
  it("rejects year 0000 and malformed text, accepts real dates", () => {
    expect(isIsoDate("0000-01-01")).toBe(false);
    expect(isIsoDate("0001-01-01")).toBe(true);
    expect(isIsoDate("2026-13-45")).toBe(false);
    expect(isIsoDate("2026-0")).toBe(false);
  });
  it("flags malformed or partial dates as invalid and never reports a range from partial text", () => {
    expect(dateRangeErrors("2026-02-1", "2026-02-")).toEqual({ from: "u19rep.date.invalid", to: "u19rep.date.invalid" });
    expect(dateRangeErrors("2026-13-45", "2026-12-31")).toEqual({ from: "u19rep.date.invalid" });
    expect(dateRangeErrors("2026-05-01", "2026-04-01")).toEqual({ to: "u19rep.date.range" });
    expect(dateRangeErrors("2026-04-01", "2026-04-01")).toEqual({});
    expect(dateRangeErrors("", "")).toEqual({});
  });
});

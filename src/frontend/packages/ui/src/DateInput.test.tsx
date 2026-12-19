import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { DateFormatProvider, DateInput, displayDateToIso, isValidIsoDate, isoToDisplayDate, normalizeDateDigits } from "./DateInput";

describe("DateInput (locale-independent date entry)", () => {
  it("is a left-to-right text field, never the native date control whose text follows the browser locale", () => {
    render(<DateInput aria-label="d" value="" onChange={() => {}} />);
    const el = screen.getByLabelText("d");
    expect(el).toHaveAttribute("type", "text");
    expect(el).toHaveAttribute("dir", "ltr");
    expect(el).not.toHaveAttribute("inputmode");            // a numeric pad often has no hyphen
    expect(el).toHaveAttribute("maxlength", "10");
    expect(el).toHaveAttribute("placeholder", "yyyy-mm-dd");
  });
  it("normalises Arabic-Indic and extended digits and unicode minus signs to the ISO text", () => {
    expect(normalizeDateDigits("٢٠٢٦-٠٣-٣١")).toBe("2026-03-31");
    expect(normalizeDateDigits("۲۰۲۶−۰۳‐۳۱")).toBe("2026-03-31");
    expect(normalizeDateDigits("2026-03-31")).toBe("2026-03-31");
  });
  it("every digit 0-9 of both Arabic digit sets maps to Latin (U+0660..0669 and U+06F0..06F9)", () => {
    expect(normalizeDateDigits("٠١٢٣٤٥٦٧٨٩")).toBe("0123456789");
    expect(normalizeDateDigits("۰۱۲۳۴۵۶۷۸۹")).toBe("0123456789");
  });
  it("reports the normalised text and passes aria attributes through", () => {
    const onChange = vi.fn();
    render(<DateInput aria-label="d" aria-invalid={true} aria-describedby="h" value="" onChange={onChange} />);
    const el = screen.getByLabelText("d");
    fireEvent.change(el, { target: { value: "٢٠٢٦-٠١-٠٥" } });
    expect(onChange).toHaveBeenCalledWith("2026-01-05");
    expect(el).toHaveAttribute("aria-invalid", "true");
    expect(el).toHaveAttribute("aria-describedby", "h");
  });
});

describe("DateInput company date format (QA-018)", () => {
  it("validates real calendar dates only (no time zone, leap years)", () => {
    expect(isValidIsoDate("2024-02-29")).toBe(true);
    expect(isValidIsoDate("2026-02-29")).toBe(false);
    expect(isValidIsoDate("2026-13-01")).toBe(false);
    expect(isValidIsoDate("2026-04-31")).toBe(false);
    expect(isValidIsoDate("2026-4-3")).toBe(false);
  });
  it("converts between ISO and each company format and back without loss", () => {
    expect(isoToDisplayDate("2026-03-31", "dd/MM/yyyy")).toBe("31/03/2026");
    expect(isoToDisplayDate("2026-03-31", "MM/dd/yyyy")).toBe("03/31/2026");
    expect(displayDateToIso("31/03/2026", "dd/MM/yyyy")).toBe("2026-03-31");
    expect(displayDateToIso("٠٣/٣١/٢٠٢٦", "MM/dd/yyyy")).toBe("2026-03-31");
    expect(displayDateToIso("1.2.2026", "dd/MM/yyyy")).toBe("2026-02-01");
    expect(displayDateToIso("31/02/2026", "dd/MM/yyyy")).toBeNull();
    expect(displayDateToIso("2026-03-31", "dd/MM/yyyy")).toBe("2026-03-31");   // year-first is always ISO
  });
  it("shows the company format, reports ISO, and marks an impossible date invalid after leaving the field", () => {
    const onChange = vi.fn();
    render(<DateFormatProvider value="dd/MM/yyyy"><DateInput aria-label="d" value="2026-03-31" onChange={onChange} /></DateFormatProvider>);
    const el = screen.getByLabelText("d") as HTMLInputElement;
    expect(el.value).toBe("31/03/2026");
    expect(el).toHaveAttribute("placeholder", "dd/mm/yyyy");
    fireEvent.change(el, { target: { value: "05/01/2026" } });
    expect(onChange).toHaveBeenLastCalledWith("2026-01-05");
    fireEvent.change(el, { target: { value: "31/02/2026" } });
    expect(onChange).toHaveBeenLastCalledWith("31/02/2026");   // not ISO: the server refuses it
    expect(el).not.toHaveAttribute("aria-invalid");
    fireEvent.blur(el);
    expect(el).toHaveAttribute("aria-invalid", "true");
  });
  it("the optional calendar button has an accessible name and the native picker stays out of the tab order", () => {
    render(<DateInput aria-label="d" value="" onChange={() => {}} pickerLabel="Open calendar" />);
    expect(screen.getByRole("button", { name: "Open calendar" })).toBeInTheDocument();
    expect(document.querySelector('input[type="date"]')).toHaveAttribute("tabindex", "-1");
  });
  it("redraws the same date when only the company format changes while the field is not focused (F4)", () => {
    const { rerender } = render(<DateFormatProvider value="yyyy-MM-dd"><DateInput aria-label="d" value="2026-12-31" onChange={() => {}} /></DateFormatProvider>);
    expect(screen.getByLabelText("d")).toHaveValue("2026-12-31");
    rerender(<DateFormatProvider value="dd/MM/yyyy"><DateInput aria-label="d" value="2026-12-31" onChange={() => {}} /></DateFormatProvider>);
    expect(screen.getByLabelText("d")).toHaveValue("31/12/2026");
  });
});

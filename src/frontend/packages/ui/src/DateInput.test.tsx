import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { DateInput, normalizeDateDigits } from "./DateInput";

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

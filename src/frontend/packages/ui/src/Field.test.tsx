import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { Field } from "./Field";
import { I18nProvider } from "./i18n";

const catalog = { ar: { "form.help_for": "مساعدة: {label}" }, en: { "form.help_for": "Help for {label}" } };
const wrap = (ui: React.ReactElement) => { localStorage.setItem("hasm.locale", "en"); return render(<I18nProvider catalog={catalog}>{ui}</I18nProvider>); };

describe("Field (shared, packages/ui; moved from apps/web, D-435)", () => {
  it("labels the control, and links hint, error and an outside message through aria-describedby", () => {
    wrap(<Field id="f1" label="Name" hint="A hint" error="Bad" required describedBy="banner-1">{(a) => <input {...a} />}</Field>);
    const input = screen.getByLabelText(/Name/);
    expect(input).toHaveAttribute("aria-invalid", "true");
    expect(input).toHaveAttribute("aria-required", "true");
    expect(input.getAttribute("aria-describedby")).toBe("f1-error f1-hint banner-1");
    expect(document.getElementById("f1-error")).toHaveTextContent("Bad");
    expect(document.querySelector(".field")).toHaveClass("field-invalid");
  });
  it("a field without error or help is plain: no invalid flag, no help button", () => {
    wrap(<Field id="f2" label="Code">{(a) => <input {...a} />}</Field>);
    expect(screen.getByLabelText("Code")).toHaveAttribute("aria-invalid", "false");
    expect(screen.queryByRole("button")).toBeNull();
  });
  it("on-demand help: hidden text is the description, the button opens it, Escape closes it, an error shows it", async () => {
    const { rerender } = wrap(<Field id="f3" label="Rate" help="Explains the rate">{(a) => <input {...a} />}</Field>);
    const help = document.getElementById("f3-help")!;
    expect(help).toHaveClass("visually-hidden");
    expect(screen.getByLabelText("Rate").getAttribute("aria-describedby")).toContain("f3-help");
    const btn = screen.getByRole("button", { name: "Help for Rate" });
    await userEvent.click(btn);
    expect(help).toHaveClass("hint");
    await userEvent.type(btn, "{Escape}");
    expect(help).toHaveClass("visually-hidden");
    rerender(<I18nProvider catalog={catalog}><Field id="f3" label="Rate" help="Explains the rate" error="Required">{(a) => <input {...a} />}</Field></I18nProvider>);
    expect(document.getElementById("f3-help")).toHaveClass("hint");
  });
  it("labelHidden keeps the accessible name without drawing it, and a size role sets the wrapper attribute", () => {
    wrap(<Field id="f4" label="Date" labelHidden size="S">{(a) => <input {...a} />}</Field>);
    expect(screen.getByLabelText("Date")).toBeInTheDocument();
    expect(document.querySelector("label")).toHaveClass("visually-hidden");
    expect(document.querySelector(".field")).toHaveAttribute("data-field-size", "s");
  });
});

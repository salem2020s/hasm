import { WorkspaceLayoutProvider, I18nProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";
import { parsePasted } from "./calculator/Calculator";
import { catalog } from "./messages";
import { ALL_PERMISSIONS, signedIn } from "./test-utils";

let prefs = createMemoryPreferenceStore();
async function enter(locale: "en" | "ar" = "en", perms = ALL_PERMISSIONS) {
  const c = signedIn({ selectCompany: vi.fn().mockResolvedValue({ companyId: "c1" }) }, perms);
  localStorage.setItem("hasm.locale", locale);
  window.location.hash = "#/";
  render(<I18nProvider catalog={catalog}><WorkspaceLayoutProvider preferences={prefs}><App client={c} /></WorkspaceLayoutProvider></I18nProvider>);
  await screen.findByTestId("view-menu-button");
  return c;
}
const choose = async (id: string) => { await userEvent.click(screen.getByTestId("view-menu-button")); await userEvent.click(await screen.findByTestId(`view-menu-${id}`)); };
const display = () => screen.getByTestId("calc-display") as HTMLInputElement;
beforeEach(() => { prefs = createMemoryPreferenceStore(); localStorage.clear(); });

describe("Calculator (W2-S5)", () => {
  it("is hidden by default; the View entry is an unchecked checkbox that shows a labelled region", async () => {
    await enter();
    expect(screen.queryByTestId("calculator")).toBeNull();
    await userEvent.click(screen.getByTestId("view-menu-button"));
    const entry = screen.getByTestId("view-menu-calculator");
    expect(entry).toHaveAttribute("role", "menuitemcheckbox");
    expect(entry).toHaveAttribute("aria-checked", "false");
    await userEvent.click(entry);
    expect(screen.getByTestId("workspace-toolbay")).toBeInTheDocument();
    expect(screen.getByRole("group", { name: "Calculator" })).toBeInTheDocument();
  });

  it("computes 0.1 + 0.2 = 0.3 with the keypad and copies the result", async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    await enter();
    await choose("calculator");
    Object.defineProperty(navigator, "clipboard", { value: { writeText }, configurable: true });
    for (const id of ["calc-key-digit-0", "calc-key-point", "calc-key-digit-1", "calc-key-op-add", "calc-key-digit-0", "calc-key-point", "calc-key-digit-2", "calc-key-equals"]) await userEvent.click(screen.getByTestId(id));
    expect(display().value).toBe("0.3");
    await userEvent.click(screen.getByTestId("calc-copy"));
    expect(writeText).toHaveBeenCalledWith("0.3");
    expect(screen.getByTestId("calc-message")).toHaveTextContent("Result copied");
  });

  it("is keyboard operable: operators, Enter, Escape clears; division by zero reports an error and disables copy", async () => {
    await enter();
    await choose("calculator");
    display().focus();
    await userEvent.keyboard("5/0{Enter}");
    expect(screen.getByTestId("calc-message")).toHaveTextContent("Cannot divide by zero");
    expect(screen.getByTestId("calc-copy")).toBeDisabled();
    await userEvent.keyboard("{Escape}");
    expect(display().value).toBe("0");
    await userEvent.keyboard("-2*4{Enter}");
    expect(display().value).toBe("−8");
    expect(screen.getByTestId("calc-copy")).toBeEnabled();
  });

  it("display precision is configurable and only changes the shown rounding", async () => {
    await enter();
    await choose("calculator");
    display().focus();
    await userEvent.keyboard("2/3{Enter}");
    expect(display().value).toBe("0.6667");
    await userEvent.selectOptions(screen.getByTestId("calc-precision"), "2");
    expect(display().value).toBe("0.67");
    await userEvent.selectOptions(screen.getByTestId("calc-precision"), "8");
    expect(display().value).toBe("0.66666667");
  });

  it("typed input survives hiding the panel and Focus Mode", async () => {
    await enter();
    await choose("calculator");
    display().focus();
    await userEvent.keyboard("12.5+");
    await choose("calculator"); // hide
    expect(screen.queryByTestId("calculator")).toBeNull();
    await choose("focus");
    await choose("focus");
    await choose("calculator");
    expect(screen.getByTestId("calc-trace")).toHaveTextContent("12.5 +");
    display().focus();
    await userEvent.keyboard("7.5{Enter}");
    expect(display().value).toBe("20");
  });

  it("makes no API call of its own and needs no permission", async () => {
    const c = await enter("en", []);
    const before = Object.values(c).filter((f) => vi.isMockFunction(f)).reduce((n, f) => n + (f as ReturnType<typeof vi.fn>).mock.calls.length, 0);
    await choose("calculator");
    display().focus();
    await userEvent.keyboard("1+1{Enter}");
    const after = Object.values(c).filter((f) => vi.isMockFunction(f)).reduce((n, f) => n + (f as ReturnType<typeof vi.fn>).mock.calls.length, 0);
    expect(display().value).toBe("2");
    expect(after).toBe(before);
  });

  it("Arabic: labelled in Arabic, display stays left-to-right, Arabic-Indic digits typed are read exactly", async () => {
    await enter("ar");
    await choose("calculator");
    expect(screen.getByRole("group", { name: "الحاسبة" })).toBeInTheDocument();
    expect(display()).toHaveAttribute("dir", "ltr");
    expect(screen.getByTestId("calc-key-equals")).toHaveAccessibleName("يساوي");
    display().focus();
    await userEvent.keyboard("١٢٫٥+٢{Enter}");
    expect(display().value).toBe("14.5");
  });

  it("paste reads a grouped Arabic-Indic number exactly and refuses non-numeric text", async () => {
    await enter();
    await choose("calculator");
    display().focus();
    await userEvent.paste("١٬٢٣٤٫٥");
    expect(display().value).toBe("1234.5");
    await userEvent.paste("abc");
    expect(display().value).toBe("1234.5");
  });

  it("typing and pasting agree: '1,000' is 1000 both ways; ',' is a grouping mark, never a decimal point", async () => {
    await enter();
    await choose("calculator");
    display().focus();
    await userEvent.keyboard("1,000");
    expect(display().value).toBe("1000");
    await userEvent.keyboard("{Escape}");
    await userEvent.paste("1,000");
    expect(display().value).toBe("1000");
  });

  it("refuses ambiguous, malformed or oversized paste with a message and changes nothing", async () => {
    await enter();
    await choose("calculator");
    display().focus();
    await userEvent.keyboard("42");
    for (const bad of ["1,23", ".", "-", "1e5", "5."]) {
      await userEvent.paste(bad);
      expect(display().value).toBe("42");
      expect(screen.getByTestId("calc-message")).toHaveTextContent("not a clear number");
    }
    await userEvent.paste("1".repeat(31));
    expect(display().value).toBe("42");
    expect(screen.getByTestId("calc-message")).toHaveTextContent("30 digits");
  });

  it("focus returns to the display after a keypad click, so typed digits continue", async () => {
    await enter();
    await choose("calculator");
    await userEvent.click(screen.getByTestId("calc-key-digit-4"));
    expect(display()).toHaveFocus();
    await userEvent.keyboard("2");
    expect(display().value).toBe("42");
  });

  it("the polite live region announces only a finished result, not every keystroke", async () => {
    await enter();
    await choose("calculator");
    display().focus();
    await userEvent.keyboard("6*7");
    expect(screen.getByTestId("calc-result-live")).toHaveTextContent("");
    expect(screen.getByTestId("calc-result-live")).toHaveAttribute("aria-live", "polite");
    expect(display()).not.toHaveAttribute("aria-live");
    await userEvent.keyboard("{Enter}");
    expect(screen.getByTestId("calc-result-live")).toHaveTextContent("42");
  });

  it("AR and EN notes state the same rounding rule", () => {
    expect(catalog.en["calc.note"]).toContain("half away from zero");
    expect(catalog.ar["calc.note"]).toContain("بعيدًا عن الصفر");
  });

  it("parsePasted follows the amount rules", () => {
    expect(parsePasted("١٢٣٫٤٥")).toEqual({ value: "123.45" });
    expect(parsePasted("\u2212٥")).toEqual({ value: "-5" });
    expect(parsePasted("1,234.5")).toEqual({ value: "1234.5" });
    expect(parsePasted("1.234,5")).toEqual({ error: "invalid" });
    expect(parsePasted("")).toEqual({ error: "invalid" });
  });
});

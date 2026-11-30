import { fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { beforeEach, describe, expect, it } from "vitest";
import { I18nProvider } from "@hasm/ui";
import { Field } from "./components";
import { catalog } from "./messages";
import { renderApp, signedIn } from "./test-utils";

const mount = (locale: "ar" | "en", ui: React.ReactNode) => {
  localStorage.setItem("hasm.locale", locale);
  return render(<I18nProvider catalog={catalog}>{ui}</I18nProvider>);
};

describe("QA-11 checkbox fields (Arabic RTL and English LTR)", () => {
  for (const [locale, dir] of [["ar", "rtl"], ["en", "ltr"]] as const) {
    it(`${locale}: the label names its checkbox, the hint and the error describe it, and the direction follows the language`, async () => {
      mount(locale, <Field id="enabled" label="Enabled" hint="Help text" error="Required">{(aria) => <input {...aria} type="checkbox" />}</Field>);
      expect(document.documentElement.dir).toBe(dir);
      const box = screen.getByRole("checkbox", { name: "Enabled" });
      expect(box).toHaveAccessibleDescription("Required Help text");
      expect(box).toHaveAttribute("aria-invalid", "true");
      await userEvent.click(screen.getByText("Enabled"));                       // the label toggles it
      expect(box).toBeChecked();
    });

    it(`${locale}: a label that wraps its checkbox keeps the control inside the label and the keyboard toggles it`, async () => {
      mount(locale, <><label className="check"><input type="checkbox" /> Include zero</label><label><input type="radio" name="r" /> Choice</label></>);
      const box = screen.getByRole("checkbox", { name: "Include zero" });
      expect(box.parentElement?.tagName).toBe("LABEL");
      box.focus();
      await userEvent.keyboard(" ");
      expect(box).toBeChecked();
      expect(screen.getByRole("radio", { name: "Choice" }).closest("label")).not.toBeNull();
    });
  }

  it("a disabled fieldset disables its controls and its legend names the group", () => {
    mount("en", <fieldset disabled><legend>Columns</legend><label><input type="checkbox" /> Code</label></fieldset>);
    expect(screen.getByRole("group", { name: "Columns" })).toBeDisabled();
    expect(screen.getByRole("checkbox", { name: "Code" })).toBeDisabled();
  });
});

describe("QA-10 sidebar in the application (Arabic)", () => {
  beforeEach(() => { localStorage.setItem("hasm.locale", "ar"); });
  const go = async (hash: string) => {
    await screen.findByTestId("company-name");
    window.location.hash = hash;
    fireEvent(window, new HashChangeEvent("hashchange"));
  };

  it("the group of the current route opens by itself, every other group stays closed, and nothing was removed", async () => {
    renderApp(signedIn());
    await go("#/company/currencies");
    const company = await screen.findByRole("menuitem", { name: /إدارة الشركة/ });
    await screen.findByRole("menuitem", { name: "العملات" });
    expect(company).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByRole("menuitem", { name: "العملات" })).toHaveAttribute("aria-current", "page");
    const nav = screen.getByRole("menubar");
    expect(nav.closest("nav")).toHaveClass("cascading-menu-vertical");
    // collapsing the group hides all its entries; opening it again restores every one of them in the same order
    const labels = () => Array.from(nav.querySelectorAll(":scope > li > ul [role='menuitem']")).map((e) => e.textContent);
    const before = labels();
    expect(before.length).toBeGreaterThan(2);
    await userEvent.click(company);
    expect(company).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByRole("menuitem", { name: "العملات" })).toBeNull();
    await userEvent.click(company);
    expect(labels()).toEqual(before);
  });

  it("the open state survives navigating inside the app (component state for the session)", async () => {
    renderApp(signedIn());
    await go("#/company/currencies");
    const company = await screen.findByRole("menuitem", { name: /إدارة الشركة/ });
    await screen.findByRole("menuitem", { name: "العملات" });
    await go("#/");
    expect(company).toHaveAttribute("aria-expanded", "true");                 // left open by the user's last navigation, not collapsed behind them
  });
});

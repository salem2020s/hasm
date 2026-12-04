import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { ActionMenu, I18nProvider } from "./index";

/** R5-1a: the shared button menu used for the header's user group. Same interaction contract as the View and Help menus, in LTR and RTL. */
const catalog = { ar: {}, en: {} };
function setup(locale: "en" | "ar", onPick = vi.fn()) {
  function Page() {
    const [memo, setMemo] = useState("");
    return (
      <I18nProvider catalog={catalog} defaultLocale={locale}>
        <label>Memo<input value={memo} onChange={(e) => setMemo(e.target.value)} /></label>
        <ActionMenu testId="um" label="Layla" ariaLabel="User menu: Layla" items={[
          { id: "a", label: "Notes", testId: "um-a", onSelect: () => onPick("a") },
          { id: "b", label: "Security", testId: "um-b", current: true, onSelect: () => onPick("b") },
          { id: "c", label: "Sign out", testId: "um-c", onSelect: () => onPick("c") },
        ]} />
      </I18nProvider>
    );
  }
  render(<Page />);
  return onPick;
}

describe.each(["en", "ar"] as const)("ActionMenu (%s)", (locale) => {
  it("is closed by default, named with its visible text, and opens on click with menuitems", async () => {
    setup(locale);
    const btn = screen.getByTestId("um-button");
    expect(btn).toHaveAttribute("aria-haspopup", "menu");
    expect(btn).toHaveAttribute("aria-expanded", "false");
    expect(btn).toHaveAccessibleName("User menu: Layla");
    expect(btn).toHaveTextContent("Layla");
    expect(screen.queryByRole("menu")).toBeNull();
    await userEvent.click(btn);
    expect(btn).toHaveAttribute("aria-expanded", "true");
    expect(screen.getAllByRole("menuitem").map((e) => e.textContent)).toEqual(["Notes", "Security", "Sign out"]);
    expect(screen.getByTestId("um-b")).toHaveAttribute("aria-current", "page");
    expect(screen.getByTestId("um-a")).not.toHaveAttribute("aria-current");
  });

  it("keyboard: ArrowDown opens on the first entry, arrows wrap, Home/End, Escape closes and returns focus to the button", async () => {
    setup(locale);
    const btn = screen.getByTestId("um-button");
    btn.focus();
    await userEvent.keyboard("{ArrowDown}");
    await vi.waitFor(() => expect(screen.getByTestId("um-a")).toHaveFocus());
    await userEvent.keyboard("{ArrowDown}");
    expect(screen.getByTestId("um-b")).toHaveFocus();
    await userEvent.keyboard("{End}");
    expect(screen.getByTestId("um-c")).toHaveFocus();
    await userEvent.keyboard("{ArrowDown}");
    expect(screen.getByTestId("um-a")).toHaveFocus();
    await userEvent.keyboard("{ArrowUp}");
    expect(screen.getByTestId("um-c")).toHaveFocus();
    await userEvent.keyboard("{Home}");
    expect(screen.getByTestId("um-a")).toHaveFocus();
    await userEvent.keyboard("{Escape}");
    expect(screen.queryByRole("menu")).toBeNull();
    expect(btn).toHaveFocus();
  });

  it("ArrowUp on the closed button opens on the last entry; Tab closes without moving focus into the menu", async () => {
    setup(locale);
    screen.getByTestId("um-button").focus();
    await userEvent.keyboard("{ArrowUp}");
    await vi.waitFor(() => expect(screen.getByTestId("um-c")).toHaveFocus());
    await userEvent.tab();
    expect(screen.queryByRole("menu")).toBeNull();
  });

  it("choosing an entry runs exactly that action once, closes the menu and leaves typed input untouched", async () => {
    const pick = setup(locale);
    await userEvent.type(screen.getByLabelText("Memo"), "draft text");
    await userEvent.click(screen.getByTestId("um-button"));
    await userEvent.click(screen.getByTestId("um-c"));
    expect(pick.mock.calls).toEqual([["c"]]);
    expect(screen.queryByRole("menu")).toBeNull();
    expect(screen.getByLabelText("Memo")).toHaveValue("draft text");
    expect(screen.getByTestId("um-button")).toHaveFocus();
  });

  it("an outside press closes the menu without running anything; opening alone runs nothing", async () => {
    const pick = setup(locale);
    await userEvent.click(screen.getByTestId("um-button"));
    expect(pick).not.toHaveBeenCalled();
    await userEvent.click(screen.getByLabelText("Memo"));
    expect(screen.queryByRole("menu")).toBeNull();
    expect(pick).not.toHaveBeenCalled();
  });

  it("a second click on the button closes the menu", async () => {
    setup(locale);
    await userEvent.click(screen.getByTestId("um-button"));
    await userEvent.click(screen.getByTestId("um-button"));
    expect(screen.queryByRole("menu")).toBeNull();
  });
});

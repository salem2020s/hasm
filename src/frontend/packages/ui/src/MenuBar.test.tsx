import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { ActionMenu, I18nProvider, MenuBar } from "./index";

/** R5-1b: the menu bar hosts the header button menus; it adds only arrow movement between the menu buttons (mirrored in RTL). */
const catalog = { ar: {}, en: {} };
function setup(locale: "en" | "ar") {
  const picked: string[] = [];
  render(
    <I18nProvider catalog={catalog} defaultLocale={locale}>
      <button type="button" data-testid="before">before</button>
      <MenuBar label="Application menus">
        <ActionMenu testId="m1" label="Go" ariaLabel="Go" items={[{ id: "a", label: "A1", testId: "m1-a", onSelect: () => picked.push("a") }, { id: "b", label: "A2", testId: "m1-b", onSelect: () => picked.push("b") }]} />
        <ActionMenu testId="m2" label="View" ariaLabel="View" items={[{ id: "c", label: "B1", testId: "m2-c", onSelect: () => picked.push("c") }]} />
        <ActionMenu testId="m3" label="Help" ariaLabel="Help" items={[{ id: "d", label: "C1", testId: "m3-d", onSelect: () => picked.push("d") }]} />
      </MenuBar>
    </I18nProvider>,
  );
  return picked;
}

describe.each(["en", "ar"] as const)("MenuBar (%s)", (locale) => {
  const fwd = locale === "ar" ? "{ArrowLeft}" : "{ArrowRight}";
  const back = locale === "ar" ? "{ArrowRight}" : "{ArrowLeft}";

  it("is a labelled toolbar of the menu buttons", () => {
    setup(locale);
    const bar = screen.getByRole("toolbar", { name: "Application menus" });
    expect(bar.querySelectorAll("button[aria-haspopup='menu']")).toHaveLength(3);
  });

  it("moves between menu buttons with the arrow in the reading direction, wraps, Home/End; never opens a menu", async () => {
    setup(locale);
    screen.getByTestId("m1-button").focus();
    await userEvent.keyboard(fwd);
    expect(screen.getByTestId("m2-button")).toHaveFocus();
    await userEvent.keyboard(fwd);
    expect(screen.getByTestId("m3-button")).toHaveFocus();
    await userEvent.keyboard(fwd);
    expect(screen.getByTestId("m1-button")).toHaveFocus();
    await userEvent.keyboard(back);
    expect(screen.getByTestId("m3-button")).toHaveFocus();
    await userEvent.keyboard("{Home}");
    expect(screen.getByTestId("m1-button")).toHaveFocus();
    await userEvent.keyboard("{End}");
    expect(screen.getByTestId("m3-button")).toHaveFocus();
    expect(screen.queryByRole("menu")).toBeNull();
  });

  it("leaves arrow keys inside an open menu to that menu, and Tab still moves one button at a time", async () => {
    const picked = setup(locale);
    screen.getByTestId("m1-button").focus();
    await userEvent.keyboard("{ArrowDown}");
    await waitFor(() => expect(screen.getByTestId("m1-a")).toHaveFocus());
    await userEvent.keyboard(fwd);                       // inside the open menu: not a bar move
    expect(screen.getByTestId("m1-a")).toHaveFocus();
    await userEvent.keyboard("{Escape}");
    expect(screen.getByTestId("m1-button")).toHaveFocus();
    await userEvent.tab();
    expect(screen.getByTestId("m2-button")).toHaveFocus();
    expect(picked).toEqual([]);
  });

  it("an open button does not move on the arrow (its menu owns the keyboard) and modified arrows are ignored", async () => {
    setup(locale);
    const first = screen.getByTestId("m1-button");
    first.focus();
    await userEvent.keyboard("{Shift>}" + fwd + "{/Shift}");
    expect(first).toHaveFocus();
    await userEvent.click(first);                        // open by click: the first entry takes focus, then focus is put back on the button
    await waitFor(() => expect(screen.getByTestId("m1-a")).toHaveFocus());
    first.focus();
    await userEvent.keyboard(fwd);
    expect(first).toHaveFocus();
  });
});

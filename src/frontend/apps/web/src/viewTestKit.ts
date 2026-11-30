import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { expect } from "vitest";
import type { PreferenceStore } from "@hasm/ui";

/**
 * Shared assertions of the W1-S4 view-preference tests (one contract for every screen): required columns are shown checked and cannot be unchecked, optional ones can be hidden,
 * and the header cells always line up with the body cells. Presentation only.
 */
export async function openChooser(testId: string) {
  await userEvent.click(screen.getByTestId(`${testId}-toggle`));
  return screen.getByTestId(`${testId}-panel`);
}

export async function hideOptional(testId: string, required: string[], optional: string[]) {
  const panel = await openChooser(testId);
  for (const k of required) {
    const box = within(panel).getByTestId(`${testId}-${k}`);
    expect(box).toBeDisabled();
    expect(box).toBeChecked();
  }
  for (const k of optional) await userEvent.click(within(panel).getByTestId(`${testId}-${k}`));
  for (const k of optional) expect(within(panel).getByTestId(`${testId}-${k}`)).not.toBeChecked();
}

export const aligned = (table: HTMLElement) => {
  const heads = table.querySelectorAll("thead th").length;
  for (const tr of Array.from(table.querySelectorAll("tbody tr"))) {
    if (tr.querySelectorAll("td").length > 1) expect(tr.querySelectorAll("td, th").length).toBe(heads);
  }
};

/** The stored hidden-column keys of a screen (memory store). */
export const storedHidden = (store: PreferenceStore, id: string) => store.get(`view.columns.${id}`);

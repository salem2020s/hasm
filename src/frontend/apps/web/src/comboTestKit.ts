import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";

/** Test helpers for the shared searchable Combobox (QA-08): open the field and choose the option whose text matches (the code comes first in an option's text). */
export async function pickOption(field: HTMLElement, name: RegExp | string): Promise<void> {
  await userEvent.click(field);
  await userEvent.click(within(await screen.findByRole("listbox")).getByRole("option", { name }));
}

/** The texts of the options the field offers now (opens it, reads, and closes it again with Escape; the selection is not changed). */
export async function offeredOptions(field: HTMLElement): Promise<string[]> {
  await userEvent.click(field);
  const texts = within(await screen.findByRole("listbox")).getAllByRole("option").map((o) => o.textContent ?? "");
  await userEvent.keyboard("{Escape}");
  return texts;
}

/** The options of the open list (only the Combobox listbox: native options of other selects on the page are not counted). */
export const listboxOptions = async () => within(await screen.findByRole("listbox")).getAllByRole("option");

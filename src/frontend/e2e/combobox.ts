import { expect, type Locator } from "@playwright/test";

/** Selects an option of the shared Combobox: types the search text, waits for the listbox row and clicks it (never free text). */
export async function pickOption(box: Locator, text: string): Promise<void> {
  await box.click();
  await box.fill(text);
  const option = box.page().getByRole("option", { name: new RegExp(text) }).first();
  await expect(option).toBeVisible();
  await option.click();
  await expect(box).not.toHaveValue(text);   // the input now shows the option's label ("code — name")
}

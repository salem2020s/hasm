import type { Page } from "@playwright/test";

/** R5-1a: the header's user group is one menu (notes, account security, sign out). Opens it and chooses an entry by its stable test id. */
export async function chooseAccountItem(page: Page, testId: "nav-notes" | "nav-security" | "nav-logout"): Promise<void> {
  await page.getByTestId("user-menu-button").click();
  await page.getByTestId(testId).click();
}

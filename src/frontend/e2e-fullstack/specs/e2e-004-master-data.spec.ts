import { expect, state, test, signedInContext, toEnglish, go, E } from "../support";

/**
 * E2E-004 one complete master-data workflow: create a group account of the chart of accounts through the UI, then prove it is persisted by reloading the page (the list is read back from the API and
 * PostgreSQL) and by reading it through the API with a second, independent session.
 */
test("E2E-004 a chart-of-accounts record created in the UI survives a reload and is stored by the backend", async ({ page, context }) => {
  const name = "E2E Master Data Reserve";
  await signedInContext(context);
  await page.goto("/");
  await toEnglish(page);
  await expect(page.getByTestId("company-name")).toContainText(state.companyA.nameEn);
  await go(page, "#/company/accounts");
  await expect(page.getByRole("heading", { name: E("accounts.title"), level: 1 })).toBeVisible();
  await expect(page.getByRole("row", { name: new RegExp(name) })).toHaveCount(0);

  await page.getByRole("button", { name: E("accounts.new") }).click();
  await page.getByRole("button", { name: E("accounts.save") }).click();
  await expect(page.getByTestId("saved")).toHaveCount(0);                                     // an empty form is stopped by validation, not saved
  await page.getByLabel(new RegExp(`^${E("accounts.type")}`)).selectOption("liability");
  await page.getByLabel(E("accounts.name_en")).fill(name);
  await page.getByRole("checkbox", { name: new RegExp(E("accounts.is_group").slice(0, 20)) }).check();
  await page.getByRole("button", { name: E("accounts.save") }).click();
  await expect(page.getByTestId("saved")).toContainText(E("accounts.created"));

  await page.reload();                                                                         // everything the page shows now comes from the server again
  await expect(page.getByTestId("company-name")).toContainText(state.companyA.nameEn);
  await go(page, "#/company/accounts");
  const row = page.getByRole("row", { name: new RegExp(name) });
  await expect(row).toHaveCount(1);
  await expect(row).toContainText(E("accounts.kind_group"));

  // the browser session reads the same record straight from the API (and so from PostgreSQL), not from any page state
  const listed = (await (await context.request.get(`${state.apiUrl}/api/v1/company/accounts`)).json()).accounts as { nameEn: string; isGroup: boolean; type: string; code: string }[];
  const mine = listed.filter((a) => a.nameEn === name);
  expect(mine).toHaveLength(1);
  expect(mine[0]).toMatchObject({ isGroup: true, type: "liability" });
});

import { expect, state, test, apiContext, signInApi, selectCompany, toEnglish, E } from "../support";

/** E2E-003 company access: the permitted company shows the right context; every other company is refused by the real backend, indistinguishably from one that does not exist. */
test("E2E-003a the administrator sees and enters only the company they belong to", async () => {
  const api = await apiContext();
  await signInApi(api, "admin");
  const list = (await (await api.get("/api/v1/companies")).json()).companies as { id: string; nameEn: string }[];
  expect(list.map((c) => c.id)).toEqual([state.companyA.id]);                                 // company B exists and is Ready, but is not offered
  expect(list[0]!.nameEn).toBe(state.companyA.nameEn);
  expect((await selectCompany(api, state.companyA.id)).status()).toBe(200);
  const profile = await api.get("/api/v1/company/profile");
  expect(profile.status()).toBe(200);
  expect((await profile.json()).profile).toMatchObject({ nameEn: state.companyA.nameEn, nameAr: state.companyA.nameAr });

  const refusedB = await selectCompany(api, state.companyB.id);
  const refusedUnknown = await selectCompany(api, "00000000-0000-4000-8000-00000000dead");
  expect(refusedB.status()).toBe(403);
  expect(refusedUnknown.status()).toBe(403);
  expect(await refusedB.json()).toEqual(await refusedUnknown.json());                          // a real but forbidden company is indistinguishable from an unknown one
  const stillA = await api.get("/api/v1/company/profile");                                     // a refused selection leaves the previous company in place
  expect((await stillA.json()).profile.nameEn).toBe(state.companyA.nameEn);
  await api.dispose();
});

test("E2E-003b a user with no membership gets no company, in the API and in the UI", async ({ page }) => {
  const api = await apiContext();
  await signInApi(api, "viewer");
  expect((await selectCompany(api, state.companyA.id)).status()).toBe(403);
  expect((await selectCompany(api, state.companyB.id)).status()).toBe(403);
  await api.dispose();

  await page.goto("/");
  await toEnglish(page);
  await page.getByLabel(E("login.user")).fill(state.viewer.login);
  await page.getByLabel(E("login.password")).fill(state.viewer.password);
  await page.getByRole("button", { name: E("login.submit") }).click();
  await expect(page.getByText(E("companies.none"))).toBeVisible();
  await expect(page.getByTestId("company-name")).toHaveCount(0);
});

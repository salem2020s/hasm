import { expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "../e2e/mockApi";
import { LOCALES, makeDeterministic, recorder } from "./capture";

const viewports = [[2560, 1440], [1920, 1080], [1600, 900], [1366, 768], [1280, 720], [1024, 768], [960, 600]] as const;
const forms = [
  { path: "company/details/general", name: "settings", fields: { "s-lang": "m", "s-date": "m", "s-num": "m", "s-tz": "l" } },
  { path: "company/flow-mode", name: "flow-policy", fields: { "fm-flow": "m", "fm-reason": "fluid" } },
  { path: "company/approval-policies", name: "approval-policy", fields: {
    "pol-doc": "m", "pol-source": "m", "pol-branch": "l", "pol-min": "m", "pol-jtype": "m", "pol-closing": "m",
    "pol-rate": "m", "pol-soft": "m", "pol-required": "xs", "pol-name-ar": "l", "pol-name-en": "l",
  } },
] as const;
const ranges = { xs: [72, 128], m: [192, 352], l: [256, 480], fluid: [256, 1024] } as const;

for (const locale of LOCALES) for (const [width, height] of viewports) {
  test(`RM-7c settings and policies ${locale} ${width}x${height}`, async ({ page }) => {
    const viewport = { width, height, name: `${width}x${height}` };
    const t = (key: string) => catalog[locale][key]!;
    await page.setViewportSize(viewport);
    await makeDeterministic(page);
    const api = new MockApi("web");
    api.extraPermissions = ["company.approvalpolicies.view"];
    await api.install(page);
    await page.route("**/api/v1/company/approval-policies", (route) => route.fulfill({
      json: { policies: [], documentTypes: ["journal_entry"], can: { create: true, update: true, activate: true } },
      headers: { "access-control-allow-origin": "http://127.0.0.1:4173", "access-control-allow-credentials": "true" },
    }));
    await page.goto("/");
    await page.locator("input[name=login]").waitFor();
    if (locale === "en") await page.locator(".auth-lang button").click();
    await expect(page.locator("html")).toHaveAttribute("dir", locale === "ar" ? "rtl" : "ltr");
    await page.getByLabel(t("login.user")).fill("amal");
    await page.getByLabel(t("login.password")).fill(PASSWORD);
    await page.getByRole("button", { name: t("login.submit") }).click();
    await page.getByRole("button", { name: locale === "ar" ? "شركة الأمل" : "Amal Co" }).click();
    await expect(page.getByTestId("company-name")).toBeVisible();

    for (const form of forms) {
      await page.evaluate((path) => { location.hash = `#/${path}`; }, form.path);
      if (form.name === "flow-policy") await page.getByTestId("fm-new").click();
      if (form.name === "approval-policy") await page.getByRole("button", { name: t("pol.new"), exact: true }).click();

      const measures = [];
      for (const [id, role] of Object.entries(form.fields)) {
        const input = page.locator(`#${id}`);
        const field = page.locator(`.field:has(#${id})`);
        await expect(field).toBeVisible();
        const [min, max] = ranges[role];
        const control = await input.boundingBox();
        expect(control, id).not.toBeNull();
        await expect(field).toHaveAttribute("data-field-size", role);
        expect(control!.width, id).toBeGreaterThanOrEqual(min - 1);
        expect(control!.width, id).toBeLessThanOrEqual(max + 1);
        measures.push({ id, role, width: Math.round(control!.width) });
      }
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width + 1);
      console.log("RM7C", JSON.stringify({ locale, viewport: viewport.name, form: form.name, measures }));
      await recorder(page, api, locale, viewport)("rm7c", form.name);
    }
  });
}

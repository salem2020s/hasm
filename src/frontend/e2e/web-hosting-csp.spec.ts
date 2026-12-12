import { expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "./mockApi";

test("the Web CSP blocks inline scripts and permits the configured API", async ({ page }) => {
  const mock = new MockApi("web");
  await mock.install(page);
  await page.goto("/");
  const meta = page.locator('meta[http-equiv="Content-Security-Policy"]');
  await expect(meta).toHaveAttribute("content", /(?:^|; )default-src 'self'(?:;|$)/);
  expect((await meta.getAttribute("content"))?.split("; ")).toContain(`connect-src 'self' ${API}`);

  const blocked = await page.evaluate(() => new Promise<string>((resolve) => {
    document.addEventListener("securitypolicyviolation", (event) => resolve(event.blockedURI), { once: true });
    const script = document.createElement("script");
    script.textContent = "document.documentElement.dataset.inlineScriptRan = 'true'";
    document.head.append(script);
  }));
  expect(blocked).toBe("inline");
  await expect(page.locator("html")).not.toHaveAttribute("data-inline-script-ran");

  const text = catalog.ar;
  await page.getByLabel(text["login.user"]!).fill("amal");
  await page.getByLabel(text["login.password"]!).fill(PASSWORD);
  await page.getByRole("button", { name: text["login.submit"]! }).click();
  await page.getByRole("button", { name: "شركة الأمل" }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
});

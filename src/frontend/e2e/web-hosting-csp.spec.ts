import { expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { API, MockApi, PASSWORD } from "./mockApi";

test("the Web CSP blocks inline scripts and permits the configured API", async ({ page }) => {
  const mock = new MockApi("web");
  await mock.install(page);
  const response = await page.goto("/");
  // SEC-SA-08: the policy is an HTTP header (index.html stays identical to the Tauri build, so no <meta>).
  await expect(page.locator('meta[http-equiv="Content-Security-Policy"]')).toHaveCount(0);
  const policy = response?.headers()["content-security-policy"] ?? "";
  expect(policy).toMatch(/(?:^|; )default-src 'self'(?:;|$)/);
  expect(policy.split("; ")).toContain("frame-ancestors 'none'");
  expect(policy.split("; ")).toContain(`connect-src 'self' ${API}`);
  expect(response?.headers()["x-frame-options"]).toBe("DENY");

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

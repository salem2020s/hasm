import { devices, expect, test } from "@playwright/test";
import { catalog } from "../apps/web/src/messages";
import { MockApi, PASSWORD } from "./mockApi";

/**
 * Revision 5 slice R5-1b (reviews F3 of PR 466): at the documented mobile widths (360, 390, 412 px; docs/MOBILE-WEB.md), in Arabic and English, on a page without the Help menu (home) and on pages
 * with it (journal, chart of accounts: the widest header), the phone header must not be taller than it was before the menu bar.
 *
 * The comparison is RELATIVE and made in the same run on the same page, so it does not depend on the fonts of the machine (the first version used fixed pixel ceilings measured with local fonts and
 * failed on the hosted runner, whose fallback fonts are wider). The baseline is the header as it was before the bar: the Go menu removed, View and Help back as direct header items with their
 * former padding and gaps (injected CSS, `display: contents` on the bar). The test is run with the page fonts, with a wide font (DejaVu Sans) to cover hosts with wider fallbacks, and with the wide font plus 24 px less room in the header row (a real margin, not a few pixels).
 * Browser emulation in Chromium, not a real phone.
 */
const { defaultBrowserType: _ignored, ...pixel } = devices["Pixel 7"]!;
test.use({ ...pixel });

const BEFORE_THE_BAR = `
  .app-menu-bar { display: contents !important; }
  .app-menu-bar > .action-menu { display: none !important; }
  .app-menu-bar > .view-menu > button, .app-menu-bar > .help-menu > button { padding-inline: var(--space-3) !important; }
  .app-topbar .header-tools { column-gap: var(--space-3) !important; }
  .app-topbar .header-tools button { padding-inline: var(--space-3) !important; }
`;
const WIDE_FONT = `* { font-family: "DejaVu Sans", Verdana, sans-serif !important; }`;
/** 24 px less room in the header row: proves there is a real margin (about one narrow button), not a few pixels that another host's fonts would eat (review of PR 466, hosted CI). */
const LESS_ROOM = `.app-topbar .header-tools { padding-inline-end: 24px !important; }`;

for (const font of ["page fonts", "wide font", "wide font and 24 px less room"] as const)
for (const width of [360, 390, 412, 600]) for (const lang of ["ar", "en"] as const) for (const hash of ["", "#/accounting/journal", "#/company/accounts"] as const) {
  test(`phone header ${width}px ${lang} ${hash || "home"} (${font}) is not taller than before the menu bar`, async ({ page }) => {
    await page.setViewportSize({ width, height: 844 });
    const L = (k: string) => catalog[lang][k]!;
    const api = new MockApi("web");
    api.extraPermissions = ["company.imports.view"];          // R5-B2: the File menu is present too (the widest bar: File, View, Go, Help)
    await api.install(page);
    await page.goto("/");
    if (lang === "en") await page.locator(".auth-lang button").click();
    await page.getByLabel(L("login.user")).fill("amal");
    await page.getByLabel(L("login.password")).fill(PASSWORD);
    await page.getByRole("button", { name: L("login.submit") }).click();
    await page.getByRole("button", { name: lang === "en" ? "Amal Co" : "شركة الأمل" }).click();
    await expect(page.getByTestId("company-name")).toBeVisible();
    if (hash) {
      await page.evaluate((h) => { window.location.hash = h; }, hash);
      await expect(page.getByTestId("help-menu-button")).toBeVisible();     // these pages carry the Help menu: the widest header
    }
    if (font !== "page fonts") await page.addStyleTag({ content: WIDE_FONT });
    if (font === "wide font and 24 px less room") await page.addStyleTag({ content: LESS_ROOM });
    const height = async () => (await page.locator(".app-topbar").boundingBox())!.height;
    await expect(page.getByTestId("file-menu-button")).toBeVisible();
    const withBar = await height();
    // Same run, same page, same fonts: the header as it is on main (the bar without the File menu). The File menu must not make the phone header taller than that (review F1 of PR 469).
    const hideFile = await page.addStyleTag({ content: "[data-testid=file-menu-button] { display: none !important; } .app-menu-bar > .view-menu:has([data-testid=file-menu-button]) { display: none !important; }" });
    await expect(page.getByTestId("file-menu-button")).toBeHidden();
    const withoutFile = await height();
    await hideFile.evaluate((el) => el.remove());
    await expect(page.getByTestId("file-menu-button")).toBeVisible();
    for (const b of await page.locator(".app-menu-bar button[aria-haspopup='menu']").all()) expect((await b.boundingBox())!.height, "bar button keeps the control height").toBeGreaterThanOrEqual(44);
    // PR 469 F6: below 48rem every header menu button still shows a dropdown cue (a caret drawn under the label, zero inline width) although the inline glyph is dropped.
    const popupButtons = page.locator(".app-topbar .header-tools button[aria-haspopup='menu']");
    expect(await popupButtons.count()).toBeGreaterThanOrEqual(5);
    for (const b of await popupButtons.all()) {
      const cue = await b.evaluate((el) => { const c = getComputedStyle(el, "::after"); return { content: c.content, w: parseFloat(c.width), h: parseFloat(c.height), pos: c.position, clip: c.clipPath }; });
      expect(cue.content, "caret cue present").not.toBe("none");
      expect(cue.pos).toBe("absolute");
      expect(cue.w).toBeGreaterThanOrEqual(7);
      expect(cue.h).toBeGreaterThanOrEqual(4);
    }
    for (const b of await page.locator(".app-topbar .header-tools button").all()) expect((await b.boundingBox())!.width, "header button keeps at least the 24 CSS px minimum target width (WCAG 2.2 AA 2.5.8)").toBeGreaterThanOrEqual(24);
    await page.addStyleTag({ content: BEFORE_THE_BAR });
    await expect(page.getByTestId("go-menu-button")).toBeHidden();
    const before = await height();
    // eslint-disable-next-line no-console
    console.log(`PHONE-HEADER ${font} ${width} ${lang} ${hash || "home"} withBar=${withBar} withoutFile=${withoutFile} before=${before}`);
    expect(withBar, "header with the menu bar vs the header before it, same page, same fonts").toBeLessThanOrEqual(before + 1);
    expect(withBar, "header with the File menu vs the header without it (main), same page, same fonts").toBeLessThanOrEqual(withoutFile + 1);
  });
}

test("phone header menu caret cue stays visible in forced-colors mode", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await page.emulateMedia({ forcedColors: "active" });
  const api = new MockApi("web");
  await api.install(page);
  await page.goto("/");
  await page.locator(".auth-lang button").click();
  await page.getByLabel(catalog.en["login.user"]!).fill("amal");
  await page.getByLabel(catalog.en["login.password"]!).fill(PASSWORD);
  await page.getByRole("button", { name: catalog.en["login.submit"]! }).click();
  await page.getByRole("button", { name: "Amal Co" }).click();
  await expect(page.getByTestId("company-name")).toBeVisible();
  const bg = await page.getByTestId("view-menu-button").evaluate((el) => getComputedStyle(el, "::after").backgroundColor);
  const page_bg = await page.locator(".app-topbar").evaluate((el) => getComputedStyle(el).backgroundColor);
  expect(bg, "cue is painted, not forced to the canvas colour").not.toBe(page_bg);
  expect(bg).not.toBe("rgba(0, 0, 0, 0)");
});

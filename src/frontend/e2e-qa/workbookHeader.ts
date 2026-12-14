import { expect, type Page } from "@playwright/test";

/**
 * Shared measurements for the workbook record headers (Revision 4, R4-7a/7b). The header sits above the tabs on every "Merge into header" screen, so the same checks run on each of them.
 */

/** A COMPLETE first line row sits above the sticky action bar (R4-7b, review F9): `toBeInViewport` passes with any intersection, so this compares the row's bottom edge with the bar's top edge and the window height. */
export async function expectFirstLineAboveBar(page: Page, rowTestId: string, barTestId: string, label: string) {
  const row = await page.getByTestId(rowTestId).boundingBox();
  const bar = await page.getByTestId(barTestId).boundingBox();
  const m = await page.evaluate(() => ({ inner: window.innerHeight, footer: parseFloat(getComputedStyle(document.documentElement).getPropertyValue("--workspace-footer-height")) || 0 }));
  expect(row, `${label}: first line row`).not.toBeNull();
  expect(bar, `${label}: sticky bar`).not.toBeNull();
  const bottom = Math.round(row!.y + row!.height);
  // Where the bar sits once the page outgrows the window and it is STUCK (a short page leaves it in flow right after the lines, which would make the check pass by construction): window height minus footer minus bar height.
  const stuckTop = Math.round(m.inner - m.footer - bar!.height);
  console.log(`R4-7b ${label} first-line-bottom=${bottom} bar-top=${Math.round(bar!.y)} stuck-bar-top=${stuckTop} window=${m.inner}`);
  expect(row!.y, `${label}: row starts on screen`).toBeGreaterThanOrEqual(0);
  expect(bottom, `${label}: the whole first line row ends above the sticky bar`).toBeLessThanOrEqual(Math.round(bar!.y));
  expect(bottom, `${label}: and above where the STUCK bar sits`).toBeLessThanOrEqual(stuckTop);
}

/** M-1 (UI Wave 2 review): the first line row fits its wrapper HORIZONTALLY: no inner horizontal scroll, the Remove button and the quantity input lie inside the wrapper, the quantity keeps a usable width, the page has no horizontal scroll. Returns whether the row is laid out as a table row (wide) or as a card (grid). */
export async function expectLineRowFits(page: Page, rowTestId: string, label: string, minQtyWidth = 0): Promise<"table-row" | "grid"> {
  const m = await page.evaluate((id) => {
    const row = document.querySelector(`[data-testid="${id}"]`)!;
    const wrap = row.closest("table")!.parentElement!;
    const r = (e: Element) => { const b = e.getBoundingClientRect(); return { left: b.left, right: b.right, width: b.width }; };
    const qty = row.querySelector("input[id^=cd-qty]")!;
    return { display: getComputedStyle(row).display, wrap: r(wrap), wrapScroll: wrap.scrollWidth, wrapClient: wrap.clientWidth, remove: r(row.querySelector("button.commercial-remove-line")!), qty: r(qty), qtyContent: (qty as HTMLElement).clientWidth, docScroll: document.documentElement.scrollWidth, docClient: document.documentElement.clientWidth };
  }, rowTestId);
  console.log(`M-1 ${label} layout=${m.display} wrap=${Math.round(m.wrap.width)} remove=${Math.round(m.remove.left)}..${Math.round(m.remove.right)} qty-width=${Math.round(m.qty.width)}`);
  expect(m.wrapScroll, `${label}: lines wrapper has no horizontal scroll`).toBeLessThanOrEqual(m.wrapClient);
  expect(m.docScroll, `${label}: page has no horizontal scroll`).toBeLessThanOrEqual(m.docClient);
  for (const [name, b] of [["Remove button", m.remove], ["quantity input", m.qty]] as const) {
    expect(b.left, `${label}: ${name} inside the wrapper (start edge)`).toBeGreaterThanOrEqual(m.wrap.left - 1);
    expect(b.right, `${label}: ${name} inside the wrapper (end edge)`).toBeLessThanOrEqual(m.wrap.right + 1);
  }
  expect(m.qty.width, `${label}: quantity input wide enough for its role`).toBeGreaterThanOrEqual(minQtyWidth);
  expect(m.qtyContent, `${label}: quantity value is not clipped (content box)`).toBeGreaterThan(20);
  return m.display as "table-row" | "grid";
}

/** The collapse chevron points down when the header is open and up when collapsed, in BOTH directions (review F1: an expand/collapse glyph must not mirror): no borders (they follow the writing direction) and a rotation of 0 / 180 degrees. */
export async function expectChevronVertical(page: Page, collapsed: boolean, label: string) {
  const g = await page.locator(".record-head-chevron").evaluate((el) => {
    const c = getComputedStyle(el);
    const m = c.transform === "none" ? [1, 0] : c.transform.replace(/^matrix\(|\)$/g, "").split(",").map(Number);
    return { borders: parseFloat(c.borderLeftWidth) + parseFloat(c.borderRightWidth) + parseFloat(c.borderTopWidth) + parseFloat(c.borderBottomWidth), angle: Math.abs(Math.round((Math.atan2(m[1]!, m[0]!) * 180) / Math.PI)), clip: c.clipPath, dir: getComputedStyle(document.documentElement).direction };
  });
  expect(g.borders, `${label}: no borders`).toBe(0);
  expect(g.clip, `${label}: clipped glyph`).toContain("polygon");
  expect(g.angle, `${label}: rotation (${g.dir})`).toBe(collapsed ? 180 : 0);
}

/** Each label (`dt`) of a `dl.details` sits on the same line as its value (`dd`), review F10/F11: the pair is unsplittable. */
export async function expectPairsOnOneLine(page: Page, dlTestId: string, label: string) {
  const pairs = await page.getByTestId(dlTestId).evaluate((dl) => Array.from(dl.children).map((div) => {
    const dt = div.querySelector("dt")!.getBoundingClientRect();
    const dd = div.querySelector("dd")!.getBoundingClientRect();
    return { name: div.querySelector("dt")!.textContent, dtTop: dt.top, dtBottom: dt.bottom, ddTop: dd.top, ddBottom: dd.bottom };
  }));
  expect(pairs.length, `${label}: pairs`).toBeGreaterThan(0);
  for (const p of pairs) {
    expect(p.ddTop, `${label}: "${p.name}" value starts inside the label's line`).toBeLessThan(p.dtBottom);
    expect(p.dtTop, `${label}: "${p.name}" label starts inside the value's line`).toBeLessThan(p.ddBottom);
  }
}

export async function headerHeight(page: Page, testId: string): Promise<number> {
  const b = await page.getByTestId(testId).boundingBox();
  return Math.round(b!.height);
}

/** Forced colours (Windows High Contrast, shipped by the Tauri client): the icon-only controls stay visible. The collapse glyph is a background, so its computed colour must not be the Canvas colour and its box must be drawn; the Field help button keeps its "?" text colour distinct from its Canvas background. */
export async function expectVisibleInForcedColors(page: Page, label: string) {
  await page.emulateMedia({ forcedColors: "active" });
  const r = await page.evaluate(() => {
    const probe = document.createElement("div"); probe.style.background = "Canvas"; document.body.appendChild(probe);
    const canvas = getComputedStyle(probe).backgroundColor; probe.remove();
    const chev = document.querySelector(".record-head-chevron") as HTMLElement;
    const box = chev.getBoundingClientRect();
    const help = document.querySelector(".field-help-btn") as HTMLElement | null;
    return { canvas, chevron: getComputedStyle(chev).backgroundColor, w: box.width, h: box.height, helpColor: help ? getComputedStyle(help).color : null, helpBg: help ? getComputedStyle(help).backgroundColor : null };
  });
  expect(r.chevron, `${label}: chevron colour is not Canvas`).not.toBe(r.canvas);
  expect(r.w * r.h, `${label}: chevron box`).toBeGreaterThan(0);
  if (r.helpColor) expect(r.helpColor, `${label}: help "?" colour is not its background`).not.toBe(r.helpBg);
  await page.emulateMedia({ forcedColors: "none" });
}

/** Baseline for RM-8a. Sample before focusing a line, which can scroll it under the header. */
export async function measureRestoredEditor(page: Page, screen: string, locale: string, state: string, headerId: string, rowId: string, actionsId: string) {
  await page.evaluate(() => document.fonts.ready.then(() => true));
  const rect = async (id: string) => {
    const box = await page.getByTestId(id).boundingBox();
    if (!box) throw new Error(`Missing editor component: ${id}`);
    return { top: Math.round(box.y), bottom: Math.round(box.y + box.height) };
  };
  const header = await rect(headerId);
  const row = await rect(rowId);
  const actions = await rect(actionsId);
  const scrollY = await page.evaluate(() => window.scrollY);
  const viewport = page.viewportSize()!;
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - innerWidth);
  console.log("RM8A", JSON.stringify({ screen, locale, viewport: `${viewport.width}x${viewport.height}`, state, header, row, actions, scrollY, overflow,
    target: scrollY === 0 && overflow <= 1 && header.top >= 0 && row.top >= 0 && row.bottom <= actions.top + 1 && actions.bottom <= viewport.height + 1 }));
}

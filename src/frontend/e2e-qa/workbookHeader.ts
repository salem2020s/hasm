import { expect, type Page } from "@playwright/test";

/**
 * Shared measurements for the workbook record headers (Revision 4, R4-7a/7b). The header sits above the tabs on every "Merge into header" screen, so the same checks run on each of them.
 */

/** A COMPLETE first line row sits above the sticky action bar (R4-7b, review F9): `toBeInViewport` passes with any intersection, so this compares the row's bottom edge with the bar's top edge and the window height. */
export async function expectFirstLineAboveBar(page: Page, rowTestId: string, barTestId: string, label: string) {
  const row = await page.getByTestId(rowTestId).boundingBox();
  const bar = await page.getByTestId(barTestId).boundingBox();
  const inner = await page.evaluate(() => window.innerHeight);
  expect(row, `${label}: first line row`).not.toBeNull();
  expect(bar, `${label}: sticky bar`).not.toBeNull();
  const bottom = Math.round(row!.y + row!.height);
  console.log(`R4-7b ${label} first-line-bottom=${bottom} bar-top=${Math.round(bar!.y)} window=${inner}`);
  expect(row!.y, `${label}: row starts on screen`).toBeGreaterThanOrEqual(0);
  expect(bottom, `${label}: the whole first line row ends above the sticky bar`).toBeLessThanOrEqual(Math.round(bar!.y));
  expect(bottom, `${label}: and inside the window`).toBeLessThanOrEqual(inner);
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

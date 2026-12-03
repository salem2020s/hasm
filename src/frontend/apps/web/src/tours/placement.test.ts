import { describe, expect, it } from "vitest";
import { overlapArea, placeCard } from "./placement";

const vp = { width: 1366, height: 768 };
const card = { width: 384, height: 200 };
const box = (top: number, left: number, width: number, height: number) => ({ top, left, width, height });
const cardBox = (p: { top: number; left: number }) => box(p.top, p.left, card.width, card.height);

describe("tour card placement (F-109)", () => {
  it("goes below a small target when there is room, aligned to its start edge", () => {
    const t = box(100, 300, 200, 40);
    const p = placeCard(t, card, vp, false);
    expect(p.side).toBe("below");
    expect(p.left).toBe(296);
    expect(p.top).toBeGreaterThanOrEqual(144);
    expect(overlapArea(cardBox(p), t)).toBe(0);
  });
  it("mirrors the alignment in RTL (aligned to the right edge of the target)", () => {
    const t = box(100, 700, 200, 40);
    expect(placeCard(t, card, vp, true).left).toBe(900 + 4 - 384);
  });
  it("flips above when there is no room below", () => {
    const t = box(650, 300, 200, 40);
    const p = placeCard(t, card, vp, false);
    expect(p.side).toBe("above");
    expect(overlapArea(cardBox(p), t)).toBe(0);
  });
  it("uses a side of a tall target; the end side is mirrored in RTL", () => {
    const t = box(40, 40, 600, 700);
    const ltr = placeCard(t, card, vp, false), rtl = placeCard(box(40, 726, 600, 700), card, vp, true);
    expect(ltr.side).toBe("end"); expect(ltr.left).toBeGreaterThan(640);
    expect(rtl.side).toBe("end"); expect(rtl.left + card.width).toBeLessThan(726);
    expect(overlapArea(cardBox(ltr), t)).toBe(0);
  });
  it("never covers a table target with its row actions when any side is free", () => {
    for (const rtl of [false, true]) {
      const t = box(180, 100, 560, 420);
      const p = placeCard(t, card, vp, rtl);
      expect(overlapArea(cardBox(p), t)).toBe(0);
    }
  });
  it("falls back to the corner with the least overlap and stays inside the viewport", () => {
    const t = box(8, 8, 1350, 752);
    const p = placeCard(t, card, vp, false);
    expect(p.side).toBe("corner");
    expect(p.top).toBeGreaterThanOrEqual(16); expect(p.left).toBeGreaterThanOrEqual(16);
    expect(p.top + card.height).toBeLessThanOrEqual(768 - 16); expect(p.left + card.width).toBeLessThanOrEqual(1366 - 16);
  });
  it("narrow viewport: the card shrinks to the viewport width and stays inside it", () => {
    const p = placeCard(box(100, 20, 300, 40), card, { width: 360, height: 640 }, false);
    expect(p.left).toBeGreaterThanOrEqual(16); expect(p.left + 328).toBeLessThanOrEqual(360 - 16);
  });
  it("keeps the card fully visible when the target is scrolled above or below the viewport", () => {
    for (const top of [2000, -900]) for (const rtl of [false, true]) {
      const p = placeCard(box(top, 300, 200, 40), card, vp, rtl);
      expect(p.top).toBeGreaterThanOrEqual(16); expect(p.top + card.height).toBeLessThanOrEqual(768 - 16);
      expect(p.left).toBeGreaterThanOrEqual(16); expect(p.left + card.width).toBeLessThanOrEqual(1366 - 16);
    }
  });
});

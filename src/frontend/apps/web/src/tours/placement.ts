/**
 * Pure placement of the walkthrough card relative to its target (F-109, D-372). No DOM access: rectangles in, a position out, so it is unit-tested.
 * The card is anchored beside the target and never covers it (the target of a table step includes its rows and row actions). Order: below, above, then the
 * inline sides (the reading-direction end first, so it mirrors in right-to-left); when none fits without overlap, the viewport corner that overlaps the target least.
 */
export interface Box { top: number; left: number; width: number; height: number }
export interface Placement { top: number; left: number; side: "below" | "above" | "end" | "start" | "corner" }

export const overlapArea = (a: Box, b: Box) => Math.max(0, Math.min(a.left + a.width, b.left + b.width) - Math.max(a.left, b.left)) * Math.max(0, Math.min(a.top + a.height, b.top + b.height) - Math.max(a.top, b.top));
const clamp = (v: number, lo: number, hi: number) => Math.max(lo, Math.min(v, Math.max(lo, hi)));

export function placeCard(target: Box, card: { width: number; height: number }, viewport: { width: number; height: number }, rtl: boolean, gap = 12, margin = 16): Placement {
  const w = Math.min(card.width, viewport.width - 2 * margin), h = card.height;
  const maxLeft = viewport.width - margin - w, maxTop = viewport.height - margin - h;
  const ring = 4;                                                                   // the highlight ring extends past the target
  const t: Box = { top: target.top - ring, left: target.left - ring, width: target.width + 2 * ring, height: target.height + 2 * ring };
  // aligned with the reading-direction start edge of the target, kept inside the viewport
  const alignedLeft = clamp(rtl ? t.left + t.width - w : t.left, margin, maxLeft);
  const alignedTop = clamp(t.top, margin, maxTop);
  const spaceBelow = viewport.height - margin - (t.top + t.height + gap), spaceAbove = t.top - gap - margin;
  const spaceRight = viewport.width - margin - (t.left + t.width + gap), spaceLeft = t.left - gap - margin;
  const rightLeft = t.left + t.width + gap, leftLeft = t.left - gap - w;
  const candidates: Array<[Placement["side"], boolean, number, number]> = [
    ["below", spaceBelow >= h, t.top + t.height + gap, alignedLeft],
    ["above", spaceAbove >= h, t.top - gap - h, alignedLeft],
    ["end", (rtl ? spaceLeft : spaceRight) >= w, alignedTop, rtl ? leftLeft : rightLeft],
    ["start", (rtl ? spaceRight : spaceLeft) >= w, alignedTop, rtl ? rightLeft : leftLeft],
  ];
  for (const [side, fits, top, left] of candidates) if (fits) return { side, top, left };
  const corners = [[margin, margin], [margin, maxLeft], [maxTop, margin], [maxTop, maxLeft]].map(([top, left]) => ({ top: top!, left: left!, o: overlapArea({ top: top!, left: left!, width: w, height: h }, t) }));
  corners.sort((a, b) => a.o - b.o || b.top - a.top || (rtl ? a.left - b.left : b.left - a.left));   // least overlap; ties: bottom, then the reading end
  return { side: "corner", top: corners[0]!.top, left: corners[0]!.left };
}

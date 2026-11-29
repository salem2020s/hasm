import { useEffect } from "react";

/**
 * Mobile web slice 4 (docs/MOBILE-WEB.md): one shared enhancer for every `.table-wrap` / `.data-table`, identical on Web and Tauri. Presentation only: it adds
 * attributes, never removes or reorders content, never changes data, and runs no business logic.
 *  - A horizontally scrolling wrapper is keyboard reachable: `tabindex=0`, `role=region`, named by the table caption (WCAG 2.1.1 / 1.4.10), and flagged
 *    `data-scrollable` while its content is wider than it (a visible hint, see mobileTables.css).
 *  - Every body cell gets `data-label` = its column header, which the card layout (`.data-table--cards`, narrow windows) prints before the value.
 *  - A header with `data-priority="low"` marks its whole column (cells get the same attribute); narrow windows hide those columns of tables that opt in
 *    with `.data-table--priority`. The same data stays reachable on a wide window and in the card layout.
 */
export function enhanceTables(root: ParentNode): void {
  root.querySelectorAll<HTMLElement>(".table-wrap").forEach((wrap) => {
    const table = wrap.querySelector<HTMLTableElement>("table.data-table");
    if (!table) return;
    const caption = table.querySelector("caption")?.textContent?.trim();
    if (wrap.getAttribute("tabindex") !== "0") wrap.setAttribute("tabindex", "0");
    if (wrap.getAttribute("role") !== "region") wrap.setAttribute("role", "region");
    if (caption && wrap.getAttribute("aria-label") !== caption) wrap.setAttribute("aria-label", caption);
    const scrollable = wrap.scrollWidth > wrap.clientWidth + 1;
    if (scrollable) { if (wrap.dataset.scrollable !== "true") wrap.dataset.scrollable = "true"; } else if ("scrollable" in wrap.dataset) delete wrap.dataset.scrollable;

    const headRow = table.tHead?.rows[table.tHead.rows.length - 1];
    if (!headRow) return;
    const heads = Array.from(headRow.cells);
    const plain = heads.every((h) => h.colSpan === 1);
    for (const body of Array.from(table.tBodies)) {
      for (const row of Array.from(body.rows)) {
        // A row that spans columns (an empty-state message) keeps no label: the card layout shows it as one block.
        if (!plain || row.cells.length !== heads.length) continue;
        heads.forEach((h, i) => {
          const cell = row.cells[i]!;
          const label = h.textContent?.trim() ?? "";
          if (label && cell.getAttribute("data-label") !== label) cell.setAttribute("data-label", label);
          const p = h.getAttribute("data-priority");
          if (p && cell.getAttribute("data-priority") !== p) cell.setAttribute("data-priority", p);
        });
      }
    }
  });
}

/** Mount once inside the signed-in shell. Re-applies after DOM changes (coalesced to one animation frame) and on resize. */
export function ResponsiveTables() {
  useEffect(() => {
    let frame = 0;
    const run = () => { frame = 0; enhanceTables(document); };
    const schedule = () => { if (!frame) frame = requestAnimationFrame(run); };
    run();
    const mo = new MutationObserver(schedule);
    mo.observe(document.body, { childList: true, subtree: true, characterData: true });
    window.addEventListener("resize", schedule);
    return () => { mo.disconnect(); window.removeEventListener("resize", schedule); if (frame) cancelAnimationFrame(frame); };
  }, []);
  return null;
}

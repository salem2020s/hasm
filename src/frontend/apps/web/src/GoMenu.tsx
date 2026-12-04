import { ActionMenu, useI18n } from "@hasm/ui";
import { useRef } from "react";
import type { PageLabels } from "./favorites/Favorites";

/**
 * The five read-only destinations of the Go menu (Revision 5 slice R5-1b; workbook "Go" rows dashboard, journal, accounts, items, report). They are ROUTES of the existing route table, not new
 * commands: the label is the sidebar's own label and an entry is offered only when the permission-filtered navigation (`pages`, the leaves of the sidebar menu) contains the route, so the
 * menu, the sidebar and Favorites always agree and an unauthorized destination is absent (its name is not leaked). The server still authorizes every request the page then makes.
 */
export const GO_ROUTES = ["/", "/accounting/journal", "/company/accounts", "/inventory/items", "/accounting/reports"] as const;

interface Props {
  route: string;
  /** Route path -> label of the pages this user may open now. */
  pages: PageLabels;
  /** Opens the route through the application's guarded navigation (the unsaved-changes blocker applies). */
  onOpen: (route: string) => void;
  /** Called with the route when a chosen entry is no longer available at the moment of choosing: nothing is opened and the caller explains why. */
  onUnavailable: (route: string) => void;
}

export function GoMenu({ route, pages, onOpen, onUnavailable }: Props) {
  const { t } = useI18n();
  // Read at the moment of choosing (not at render): a permission, company or session change since the menu was drawn must not open a page.
  const latest = useRef(pages);
  latest.current = pages;
  const entries = GO_ROUTES.filter((r) => pages.has(r));
  if (entries.length === 0) return null;
  return (
    <ActionMenu testId="go-menu" label={t("go.menu")} ariaLabel={t("go.menu")} items={entries.map((r) => ({
      id: r,
      label: pages.get(r)!,
      testId: `go-${r === "/" ? "home" : r.slice(1).replace(/\//g, "-")}`,
      current: route === r,
      onSelect: () => { if (latest.current.has(r)) onOpen(r); else onUnavailable(r); },
    }))} />
  );
}

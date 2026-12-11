import { useContext, useRef, type ComponentPropsWithoutRef } from "react";
import { HorizontalScrollRail } from "./HorizontalScrollRail";
import { WorkspaceTableScroll } from "./WorkspaceFrame";

interface TableViewportProps extends ComponentPropsWithoutRef<"div"> {
  label: string;
  /** Keep the native scrollbar for tables whose responsive layout reflows the rows. */
  workspaceRail?: boolean;
  /** Keep the name for the rail and omit the extra focus stop on the table wrapper. */
  focusable?: boolean;
}

/** Scroll owner for a single direct table, including tables with custom headers or row groups. */
export function TableViewport({ label, workspaceRail = true, focusable = true, className = "", role = "group", children, ...props }: TableViewportProps) {
  const viewport = useRef<HTMLDivElement>(null);
  const table = useRef<HTMLTableElement>(null);
  const workspace = useContext(WorkspaceTableScroll);
  const scrollport = (
    <div {...props} className={`table-wrap ${className}`.trim()} tabIndex={focusable ? 0 : undefined} role={focusable ? role : undefined} aria-label={focusable ? label : undefined}
      ref={(node) => {
        viewport.current = node;
        table.current = node?.querySelector<HTMLTableElement>(":scope > table") ?? null;
      }}>
      {children}
    </div>
  );
  if (!workspaceRail || !workspace) return scrollport;
  return (
    <div className="workspace-table-scroll">
      {scrollport}
      <HorizontalScrollRail viewport={viewport} content={table} label={workspace.label(label)} direction={workspace.direction} />
    </div>
  );
}

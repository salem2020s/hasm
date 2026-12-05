import { useI18n, useKeepInViewport, contentLanguageOf } from "@hasm/ui";
import { useEffect, useId, useRef, useState, type KeyboardEvent } from "react";
import { useTours } from "./TourContext";

/**
 * Help menu (W4-S1): a click/keyboard menu button that lists the walkthroughs of the CURRENT page so the user can start or restart one at any time. It renders nothing when the page has none
 * (no placeholder, no empty menu). Choosing an entry never changes page content or typed input; focus returns to the button when the walkthrough ends.
 */
export function HelpMenu() {
  const { t, locale } = useI18n();
  const tours = useTours();
  const [open, setOpen] = useState(false);
  const btn = useRef<HTMLButtonElement>(null);
  const root = useRef<HTMLSpanElement>(null);
  const menuId = useId();
  const list = useRef<HTMLDivElement>(null);
  useKeepInViewport(list, open);
  useEffect(() => {
    if (!open) return;
    const down = (e: MouseEvent) => { if (!root.current?.contains(e.target as Node)) setOpen(false); };
    document.addEventListener("mousedown", down);
    return () => document.removeEventListener("mousedown", down);
  }, [open]);
  // The button is offered when the page has a walkthrough; it stays while the menu is open (the tour content loads on the first request).
  if (!tours || (!open && !tours.hasTours)) return null;
  const lang = contentLanguageOf(locale) === "en" ? "en" : "ar";
  const items = () => Array.from(root.current?.querySelectorAll<HTMLElement>("[role='menuitem']") ?? []);
  const openMenu = () => { tours.request(); setOpen(true); requestAnimationFrame(() => items()[0]?.focus()); };
  const close = () => { setOpen(false); btn.current?.focus(); };
  const onKey = (e: KeyboardEvent) => {
    const list = items(); const i = list.indexOf(document.activeElement as HTMLElement);
    if (e.key === "Escape") { e.preventDefault(); close(); }
    else if (e.key === "ArrowDown") { e.preventDefault(); list[(i + 1) % list.length]?.focus(); }
    else if (e.key === "ArrowUp") { e.preventDefault(); list[(i - 1 + list.length) % list.length]?.focus(); }
    else if (e.key === "Home") { e.preventDefault(); list[0]?.focus(); }
    else if (e.key === "End") { e.preventDefault(); list[list.length - 1]?.focus(); }
    else if (e.key === "Tab") setOpen(false);
  };
  return (
    <span className="help-menu" ref={root} onKeyDown={open ? onKey : undefined}>
      <button ref={btn} type="button" className="ghost" aria-haspopup="menu" aria-expanded={open} aria-controls={open ? menuId : undefined} data-testid="help-menu-button"
        onClick={() => (open ? close() : openMenu())}
        onKeyDown={(e) => { if (!open && (e.key === "ArrowDown" || e.key === "ArrowUp")) { e.preventDefault(); openMenu(); } }}>{t("tour.help")}</button>
      {open && (
        <div ref={list} id={menuId} role="menu" aria-label={t("tour.menu_label")} className="help-menu-list" data-testid="help-menu">
          {tours.available.length === 0 && <span role="menuitem" aria-disabled="true" tabIndex={-1} className="help-menu-none" data-testid="help-menu-none">{t(tours.ready ? "tour.none" : "learning.loading")}</span>}
          {tours.available.map((tour) => (
            <button key={tour.id} type="button" role="menuitem" tabIndex={-1} data-testid={`help-tour-${tour.id}`}
              onClick={() => { setOpen(false); tours.start(tour.id, btn.current); }}>{t(tours.isDismissed(tour.id) ? "tour.restart" : "tour.start", { title: tour.title[lang] })}</button>
          ))}
        </div>
      )}
    </span>
  );
}

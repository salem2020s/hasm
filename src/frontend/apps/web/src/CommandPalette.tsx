import { useI18n } from "@hasm/ui";
import { useEffect, useId, useMemo, useRef, useState, type KeyboardEvent } from "react";
import { MENU_LABEL_KEYS, executeCommand, listCommands, type CommandContext, type CommandPorts, type CommandRegistry, type CommandResult } from "./commands";
import { searchPalette, type PaletteEntry } from "./commands/paletteSearch";

interface Props {
  open: boolean;
  /** Closes the palette (focus handling is done here). */
  onClose: () => void;
  registry: CommandRegistry;
  /** Reads the CURRENT session, permissions and company (not a render-time copy): used to list and again at the moment of choosing. */
  readContext: () => CommandContext;
  /** The existing guarded navigation (the unsaved-changes guard decides whether leaving is allowed). */
  ports: CommandPorts;
  /** A refusal (stale, no longer permitted, locked, other company) or the late outcome of a guarded choice. */
  onResult: (result: CommandResult) => void;
  /** Pinned command ids (R5-4a, device-local): listed first and marked. Pins only reorder what the user may already see. */
  pins?: readonly string[];
  /** Opens the pinned-commands dialog (the caller owns it); the palette closes first. */
  onCustomize?: (opener: HTMLElement | null) => void;
}

const FOCUSABLE = "button:not([disabled]), input:not([disabled])";

/**
 * Local Command Palette (Revision 5 slice R5-5a). A modal search over the SHARED command registry: it lists only commands the signed-in user may see and that are available now (an unauthorized or
 * unavailable command is absent: its name is neither shown, matched nor counted), searches the localized labels, aliases and menu names with the shared Arabic/English normalisation, and runs the
 * chosen one through `executeCommand`, which re-checks permission, session lock and company/shell instance at the moment of choosing and goes through the unsaved-changes guard. It holds no
 * permission, navigation or business logic of its own, uses no network, storage or AI, and is identical on Web and Desktop. Focus returns to what opened it unless a command ran.
 */
export function CommandPalette({ open, onClose, registry, readContext, ports, onResult, pins = [], onCustomize }: Props) {
  const { t, tp } = useI18n();
  const [query, setQuery] = useState("");
  const [active, setActive] = useState(0);
  const root = useRef<HTMLDivElement>(null);
  const input = useRef<HTMLInputElement>(null);
  const opener = useRef<HTMLElement | null>(null);
  const restore = useRef(true);
  const read = useRef(readContext);
  read.current = readContext;
  const presented = useRef<{ companyId: string | null; epoch: number; route: string } | null>(null);
  const title = useId();
  const listId = useId();
  const status = useId();

  useEffect(() => {
    if (!open) return;
    opener.current = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    restore.current = true;
    setQuery(""); setActive(0);
    const ctx = read.current();
    presented.current = { companyId: ctx.company.id, epoch: ctx.session.epoch, route: ctx.screen.route };
    // The page behind a modal dialog is inert (no focus, pointer or keyboard); it is not remounted and its input and selection stay.
    const shell = document.querySelector<HTMLElement>(".app-shell");
    shell?.setAttribute("inert", "");
    input.current?.focus();
    return () => {
      shell?.removeAttribute("inert");
      const el = opener.current; opener.current = null;
      if (restore.current) requestAnimationFrame(() => { if (el?.isConnected) el.focus(); });
    };
  }, [open]);

  const entries: PaletteEntry[] = open
    // Evaluated at render from the current context: a permission change while the palette is open removes the entry. `unavailable` ones are not offered.
    ? listCommands(registry, read.current()).filter((c) => c.available).map((c) => ({ id: c.id, label: t(c.labelKey), group: pins.includes(c.id) ? t("qa.pinned_in", { group: t(MENU_LABEL_KEYS[c.menu]) }) : t(MENU_LABEL_KEYS[c.menu]), aliases: c.aliasKeys.map((k) => t(k)), pin: pins.indexOf(c.id) }))
      .sort((a, b) => (a.pin < 0 ? 1e6 : a.pin) - (b.pin < 0 ? 1e6 : b.pin)).map(({ pin: _p, ...e }) => e)
    : [];
  const results = useMemo(() => searchPalette(entries, query), [entries.map((e) => `${e.id}|${e.label}`).join("\n"), query]);  // eslint-disable-line react-hooks/exhaustive-deps
  const index = results.length === 0 ? -1 : Math.min(active, results.length - 1);

  useEffect(() => {
    if (index >= 0) document.getElementById(`${listId}-${index}`)?.scrollIntoView?.({ block: "nearest" });
  }, [index, listId]);

  if (!open) return null;

  const choose = (id: string) => {
    const result = executeCommand(registry, id, read.current(), ports, { presentedFor: presented.current ?? undefined, recheck: () => read.current(), onDeferred: onResult });
    // Refresh stays on the current list, so the palette restores its opener.
    restore.current = id === "view.refresh" || (result.kind !== "executed" && result.kind !== "refused-guard");
    if (result.kind !== "executed" && result.kind !== "refused-guard") onResult(result);
    onClose();
  };

  const onKey = (e: KeyboardEvent) => {
    if (e.key === "Escape") { e.preventDefault(); e.stopPropagation(); onClose(); return; }
    if (e.key === "Tab") {
      const items = Array.from(root.current?.querySelectorAll<HTMLElement>(FOCUSABLE) ?? []);
      if (items.length === 0) return;
      const first = items[0]!; const last = items[items.length - 1]!;
      if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
      else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
      return;
    }
    if (e.target !== input.current || results.length === 0) return;
    if (e.key === "ArrowDown") { e.preventDefault(); setActive((index + 1) % results.length); }
    else if (e.key === "ArrowUp") { e.preventDefault(); setActive((index - 1 + results.length) % results.length); }
    else if (e.key === "Home") { e.preventDefault(); setActive(0); }
    else if (e.key === "End") { e.preventDefault(); setActive(results.length - 1); }
    else if (e.key === "Enter") { e.preventDefault(); const r = results[index]; if (r) choose(r.id); }
  };

  return (
    <div className="dialog-backdrop palette-backdrop" data-testid="command-palette-backdrop">
      <div ref={root} role="dialog" aria-modal="true" aria-labelledby={title} className="dialog palette-dialog" data-testid="command-palette" onKeyDown={onKey}>
        <h2 id={title}>{t("cmd.palette.title")}</h2>
        <label className="palette-label" htmlFor={`${listId}-input`}>{t("cmd.palette.search")}</label>
        <input ref={input} id={`${listId}-input`} type="text" role="combobox" className="palette-input" data-testid="command-palette-input" autoComplete="off" spellCheck={false}
          aria-expanded={results.length > 0} aria-controls={listId} aria-autocomplete="list" aria-activedescendant={index >= 0 ? `${listId}-${index}` : undefined} aria-describedby={status}
          placeholder={t("cmd.palette.placeholder")} value={query} onChange={(e) => { setQuery(e.currentTarget.value); setActive(0); }} />
        <div id={status} role="status" className="palette-status" data-testid="command-palette-status">{results.length === 0 ? t("cmd.palette.none") : tp("cmd.palette.count", results.length)}</div>
        <ul id={listId} role="listbox" className="palette-list" aria-label={t("cmd.palette.title")} data-testid="command-palette-list">
          {results.map((r, i) => (
            <li key={r.id} id={`${listId}-${i}`} role="option" aria-selected={i === index} className={`palette-option${i === index ? " active" : ""}`} data-testid={`palette-${r.id}`}
              onMouseDown={(e) => e.preventDefault()} onClick={() => choose(r.id)}>
              <span className="palette-option-label">{r.label}</span>
              <span className="palette-option-group">{r.group}</span>
            </li>
          ))}
        </ul>
        <div className="actions">
          {onCustomize && <button type="button" data-testid="command-palette-customize" onClick={() => { restore.current = false; const from = opener.current; onClose(); onCustomize(from); }}>{t("qa.customize")}</button>}
          <button type="button" data-testid="command-palette-close" onClick={onClose}>{t("cmd.palette.close")}</button>
        </div>
      </div>
    </div>
  );
}

import { ActionMenu, PREFERENCE_KEYS, useI18n, usePreferenceStore } from "@hasm/ui";
import { useEffect, useId, useRef, useState } from "react";
import { executeCommand, listCommands, type CommandContext, type CommandPorts, type CommandRegistry, type CommandResult } from "./commands";
import { FIND_PIN, MAX_PINS, effectivePins, togglePin } from "./quickAccess/model";
import { useViewActionsBridge } from "./quickAccess/viewActionsBridge";

interface Props {
  registry: CommandRegistry;
  /** Reads the CURRENT session, permissions and company; the capabilities of the View surfaces are added here from the bridge. */
  readContext: (capabilities: readonly string[]) => CommandContext;
  /** The existing guarded navigation; the View handlers are added here from the bridge. */
  ports: Omit<CommandPorts, "view">;
  onFindCommands: () => void;
  onResult: (result: CommandResult) => void;
}

/**
 * Pinned commands (Revision 5 slice R5-4a): one header menu listing the commands the user pinned, plus "Customize". A presenter over the SHARED registry: only commands the signed-in user may see and
 * that are available now are listed (others are absent: no name leaks), and a choice runs through `executeCommand`, which re-checks permission, session lock and company/shell instance and goes through
 * the unsaved-changes guard exactly like the File menu and the palette. It stores command ids only (device-local); it holds no permission or business logic and no keyboard shortcut.
 */
export function QuickAccessMenu({ registry, readContext, ports, onFindCommands, onResult }: Props) {
  const { t } = useI18n();
  const store = usePreferenceStore();
  const bridge = useViewActionsBridge();
  const [raw, setRaw] = useState<unknown>(() => { try { return store?.get(PREFERENCE_KEYS.quickAccess); } catch { return undefined; } });
  useEffect(() => store?.subscribe?.(() => { try { setRaw(store.get(PREFERENCE_KEYS.quickAccess)); } catch { /* best effort */ } }), [store]);
  const [dialog, setDialog] = useState(false);
  const opener = useRef<HTMLElement | null>(null);

  const caps = () => Object.keys(bridge?.get() ?? {}).map((k) => `view.${k}`);
  const ctx = readContext(caps());
  const viewPorts = () => ({ calculator: bridge?.get().calculator, info: bridge?.get().info });
  const run = (id: string) => {
    const c = readContext(caps());
    const result = executeCommand(registry, id, c, { ...ports, view: viewPorts() }, { presentedFor: { companyId: ctx.company.id, epoch: ctx.session.epoch }, recheck: () => readContext(caps()), onDeferred: onResult });
    if (result.kind !== "executed" && result.kind !== "refused-guard") onResult(result);
  };
  const listed = listCommands(registry, ctx).filter((c) => c.available);
  const byId = new Map(listed.map((c) => [c.id, c]));
  const pins = effectivePins(raw);
  const items = pins.flatMap((id) => id === FIND_PIN
    ? [{ id, label: t("cmd.palette.open"), testId: "qa-pin-find", onSelect: onFindCommands }]
    : byId.has(id) ? [{ id, label: t(byId.get(id)!.labelKey), testId: `qa-pin-${id.replace(/\./g, "-")}`, onSelect: () => run(id) }] : []);
  const save = (ids: string[]) => { try { store?.set(PREFERENCE_KEYS.quickAccess, { v: 1, ids }); } catch { /* best effort */ } setRaw({ v: 1, ids }); };
  const reset = () => { try { store?.remove(PREFERENCE_KEYS.quickAccess); } catch { /* best effort */ } setRaw(undefined); };
  const customize = { id: "customize", label: t("qa.customize"), testId: "qa-customize", onSelect: () => { opener.current = document.querySelector<HTMLElement>("[data-testid='qa-menu-button']"); setDialog(true); } };
  const candidates = [FIND_PIN, ...listed.map((c) => c.id)];
  const labelOf = (id: string) => id === FIND_PIN ? t("cmd.palette.open") : t(byId.get(id)!.labelKey);

  return (
    <>
      <ActionMenu testId="qa-menu" label={t("qa.menu")} ariaLabel={t("qa.menu")} items={[...items, customize]} />
      {dialog && <CustomizeDialog candidates={candidates} labelOf={labelOf} initial={pins} onSave={(ids) => { save(ids); setDialog(false); }} onReset={() => { reset(); setDialog(false); }} onCancel={() => setDialog(false)} opener={opener} />}
    </>
  );
}

function CustomizeDialog({ candidates, labelOf, initial, onSave, onReset, onCancel, opener }: {
  candidates: string[]; labelOf: (id: string) => string; initial: string[]; onSave: (ids: string[]) => void; onReset: () => void; onCancel: () => void; opener: { current: HTMLElement | null };
}) {
  const { t } = useI18n();
  const title = useId();
  const [sel, setSel] = useState<string[]>(() => initial.filter((x) => candidates.includes(x)));
  const first = useRef<HTMLInputElement>(null);
  useEffect(() => {
    first.current?.focus();
    const el = opener.current;
    return () => { requestAnimationFrame(() => { if (el?.isConnected) el.focus(); }); };
  }, [opener]);
  const full = sel.length >= MAX_PINS;
  return (
    <div className="dialog-backdrop" data-testid="qa-backdrop">
      <div role="dialog" aria-modal="true" aria-labelledby={title} className="dialog" data-testid="qa-dialog" onKeyDown={(e) => { if (e.key === "Escape") onCancel(); }}>
        <h2 id={title}>{t("qa.dialog_title")}</h2>
        <p className="hint">{t("qa.dialog_hint", { max: String(MAX_PINS) })}</p>
        <fieldset>
          <legend>{t("qa.dialog_legend")}</legend>
          {candidates.map((id, i) => (
            <div key={id} className="field"><label className="check"><input ref={i === 0 ? first : undefined} type="checkbox" data-testid={`qa-opt-${id.replace(/\./g, "-")}`} checked={sel.includes(id)}
              disabled={!sel.includes(id) && full} onChange={() => setSel(togglePin(sel, id, candidates))} /> {labelOf(id)}</label></div>
          ))}
        </fieldset>
        <p role="status" data-testid="qa-count">{t("qa.count", { n: String(sel.length), max: String(MAX_PINS) })}</p>
        <div className="actions">
          <button type="button" onClick={onCancel}>{t("cancel")}</button>
          <button type="button" data-testid="qa-reset" onClick={onReset}>{t("qa.reset")}</button>
          <button type="button" className="primary" data-testid="qa-save" onClick={() => onSave(sel)}>{t("qa.save")}</button>
        </div>
      </div>
    </div>
  );
}

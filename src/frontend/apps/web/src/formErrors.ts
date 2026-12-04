import { flushSync } from "react-dom";

/**
 * Shared error-target resolution (Revision 4, slice R4-3). A validation error list is keyed by FIELD KEY (`documentDate`, `lines[2].quantity`). Each editor that owns tabs
 * declares ONE rule set (`createErrorRules`): the tab that holds a key, the element id of its control and its label. The resolver, the summary links and the focus contract are
 * common; the draft, the validation, the capabilities and the Save boundary stay in the editor. Nothing here writes: revealing a tab and focusing a control only changes
 * which panel is visible and where the focus is.
 */
export interface ErrorFieldSpec<Tab extends string> {
  /** The tab that holds the control; null for a control outside every tab (the editor header). */
  tab: Tab | null;
  /** The element id of the control; null when the error belongs to a group of fields (the target is then the tab itself). */
  id: string | null;
  label: string;
}

export interface ErrorRulesConfig<Tab extends string> {
  /** Tab ids in display order: orders the summary and picks the tab to reveal first. */
  tabOrder: readonly Tab[];
  /** Static field keys (`documentDate`, `lines`, ...). */
  fields: Record<string, ErrorFieldSpec<Tab>>;
  /** Tab that holds the repeated lines. */
  lineTab: Tab;
  /** Column name (`quantity`) to the control id of line `index` and its label. */
  lineColumns: Record<string, { id: (index: number) => string; label: string }>;
  lineLabel: (lineNumber: number) => string;
  /** Tab of a key the editor does not know (a server-reported field): the first/main tab, or null when the editor has a header outside every tab. */
  fallbackTab: Tab | null;
}

export interface ErrorRules<Tab extends string> {
  tabOrder: readonly Tab[];
  resolve(key: string): ErrorFieldSpec<Tab>;
}

export interface ResolvedError<Tab extends string> extends ErrorFieldSpec<Tab> {
  key: string;
  message: string;
}

const LINE_KEY = /^lines\[(\d+)\]\.([A-Za-z0-9_]+)$/;

export function createErrorRules<Tab extends string>(cfg: ErrorRulesConfig<Tab>): ErrorRules<Tab> {
  return {
    tabOrder: cfg.tabOrder,
    resolve(key) {
      const known = cfg.fields[key];
      if (known) return known;
      const m = LINE_KEY.exec(key);
      if (m) {
        const index = Number(m[1]);
        const column = cfg.lineColumns[m[2]!];
        const label = column ? `${cfg.lineLabel(index + 1)} — ${column.label}` : cfg.lineLabel(index + 1);
        return { tab: cfg.lineTab, id: column ? column.id(index) : null, label };
      }
      return { tab: key.startsWith("lines") ? cfg.lineTab : cfg.fallbackTab, id: null, label: "" };
    },
  };
}

/** The errors in reading order: header controls (no tab), then each tab in display order; inside a tab by line number, then as reported. */
export function resolveErrors<Tab extends string>(errors: Record<string, string>, rules: ErrorRules<Tab>): ResolvedError<Tab>[] {
  const lineNo = (k: string) => { const m = LINE_KEY.exec(k); return m ? Number(m[1]) : -1; };
  return Object.entries(errors)
    .map(([key, message], order) => ({ ...rules.resolve(key), key, message, order }))
    .sort((a, b) => {
      const ta = a.tab === null ? -1 : rules.tabOrder.indexOf(a.tab), tb = b.tab === null ? -1 : rules.tabOrder.indexOf(b.tab);
      return ta - tb || lineNo(a.key) - lineNo(b.key) || a.order - b.order;
    })
    .map(({ order: _order, ...rest }) => rest);
}

/** The tabs that hold at least one error (the `invalid` indicator of the shared Tabs). Header controls belong to no tab. */
export function tabsWithErrors<Tab extends string>(errors: Record<string, string>, rules: ErrorRules<Tab>): Set<Tab> {
  const out = new Set<Tab>();
  for (const key of Object.keys(errors)) { const tab = rules.resolve(key).tab; if (tab) out.add(tab); }
  return out;
}

/** The first tab (display order) that holds an error, to reveal after a failed Save; null when only header controls are invalid. */
export function firstErrorTab<Tab extends string>(errors: Record<string, string>, rules: ErrorRules<Tab>): Tab | null {
  const set = tabsWithErrors(errors, rules);
  return rules.tabOrder.find((x) => set.has(x)) ?? null;
}

function usable(el: HTMLElement | null): el is HTMLElement {
  return !!el && !(el as HTMLInputElement).disabled && !el.closest("[inert], [hidden]");
}

/**
 * The one focus contract: reveal the owning tab (synchronously, so the panel is no longer inert/hidden), then focus the invalid control. When the control is not there
 * (read-only editor without the picker, a group error) the focus goes to the owning tab button instead. Never changes the draft, the revision or the saved data.
 */
export function focusErrorTarget<Tab extends string>(root: ParentNode | null, target: { tab: Tab | null; id: string | null }, reveal: (tab: Tab) => void): void {
  if (target.tab) flushSync(() => reveal(target.tab!));
  const doc = (root as Node | null)?.ownerDocument ?? document;
  const scope = root ?? doc;
  const field = target.id ? scope.querySelector<HTMLElement>(`#${CSS.escape(target.id)}`) : null;
  const disclosure = field?.closest("details");
  if (disclosure && !disclosure.open) disclosure.open = true;   // a control inside a closed disclosure (the Note) cannot take focus: open it first
  if (usable(field)) { field.focus(); return; }
  if (target.tab) {
    scope.querySelector<HTMLElement>(`[role="tab"][data-tab="${CSS.escape(target.tab)}"]`)?.focus();
  }
}

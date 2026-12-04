import { useEffect, useId, useRef, type RefObject } from "react";
import { useI18n } from "@hasm/ui";
import { focusErrorTarget, resolveErrors, type ErrorRules } from "./formErrors";

interface Props<Tab extends string> {
  errors: Record<string, string>;
  rules: ErrorRules<Tab>;
  /** Tabs the editor really shows to this user (present and enabled). A tab that is absent is never revealed: its errors are listed without a link. */
  availableTabs: ReadonlySet<string>;
  reveal: (tab: Tab) => void;
  /** The form element that contains the Tabs: scopes the fallback focus. */
  rootRef: RefObject<HTMLElement | null>;
  testId?: string;
  /** Increment after a failed Save: the summary takes the focus once (the Save button was the focus, so it is an action result, never typing). */
  focusToken?: number;
}

/** Accessible list of the errors of an editor with tabs. Each entry is a button (not an anchor: the app routes on the hash) that reveals the owning tab and focuses the field. */
export function ErrorSummary<Tab extends string>({ errors, rules, availableTabs, reveal, rootRef, testId = "error-summary", focusToken = 0 }: Props<Tab>) {
  const { t } = useI18n();
  const titleId = useId();
  const items = resolveErrors(errors, rules);
  const ref = useRef<HTMLDivElement>(null);
  const shown = items.length > 0;
  useEffect(() => { if (focusToken > 0 && shown) ref.current?.focus(); }, [focusToken]);   // eslint-disable-line react-hooks/exhaustive-deps
  if (!shown) return null;
  return (
    <div role="group" aria-labelledby={titleId} className="error-summary" data-testid={testId} tabIndex={-1} ref={ref}>
      <p id={titleId} className="error-summary-title">{t("form.error_summary", { n: items.length })}</p>
      <ul>
        {items.map((x) => {
          const text = x.label ? `${x.label}: ${x.message}` : x.message;
          const reachable = x.tab === null ? x.id !== null : availableTabs.has(x.tab);   // an error with no tab and no control (an unknown server field) has no target: plain text, never a dead link
          return (
            <li key={x.key} data-error-key={x.key}>
              {reachable
                ? <button type="button" className="error-summary-link" onClick={() => focusErrorTarget(rootRef.current, x, reveal)}>{text}</button>
                : <span>{x.tab === null ? text : `${text} (${t("form.error_summary.unavailable")})`}</span>}
            </li>
          );
        })}
      </ul>
    </div>
  );
}

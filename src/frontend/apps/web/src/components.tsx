import { ApiError } from "@hasm/api-client";
import { fieldSizeAttrs, useI18n, type FieldSize } from "@hasm/ui";
import { SHARED_SERVICE_ERRORS } from "./messages.errors";
import { createContext, useCallback, useEffect, useRef, useState, type ButtonHTMLAttributes, type ReactNode } from "react";

export type BannerKind = "error" | "success" | "warning" | "info";

/** Errors are announced (role=alert); other messages politely (role=status). */
export function Banner({ kind, children, testId, id }: { kind: BannerKind; children: ReactNode; testId?: string; id?: string }) {
  return (
    <div id={id} className={`banner banner-${kind}`} role={kind === "error" ? "alert" : "status"} data-testid={testId}>
      {children}
    </div>
  );
}

/** Saves a downloaded file (a report export) through the browser or the desktop webview: the same code on Web and Tauri. */
export function saveBlob(blob: Blob, name: string) {
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url; a.download = name;
  document.body.appendChild(a); a.click(); a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

/** Consistent page title block: heading (also the aria label of the page section), optional one-line description and page-level actions. */
export function PageHeader({ title, description, actions }: { title: string; description?: string; actions?: ReactNode }) {
  return (
    <div className="page-header">
      <div>
        <h1 id="page-title">{title}</h1>
        {description && <p className="page-description">{description}</p>}
      </div>
      {actions && <div className="page-actions">{actions}</div>}
    </div>
  );
}

/** A titled surface that groups related content. Renders a labelled group when it has a title. */
export function Card({ title, hint, children, className = "", actions }: { title?: string; hint?: string; children: ReactNode; className?: string; actions?: ReactNode }) {
  const id = title ? `card-${title.replace(/\s+/g, "-")}` : undefined;
  return (
    <section className={`card ${className}`.trim()} aria-labelledby={id}>
      {title && (actions ? <div className="card-head"><h2 id={id} className="card-title">{title}</h2><div className="card-actions">{actions}</div></div> : <h2 id={id} className="card-title">{title}</h2>)}
      {hint && <p className="hint card-hint">{hint}</p>}
      {children}
    </section>
  );
}

/** Page-load failure (F-004): the page header stays, a plain-language cause, the server message and a Retry action.
 *  While a retry runs (`busy`) the button is aria-disabled + aria-busy (it keeps focus; extra clicks are ignored). `attempt` changes after each finished retry: the message paragraph is re-created so a repeated failure is announced again by the alert. */
export function ErrorState({ title, message, onRetry, busy = false, attempt = 0, testId }: { title: string; message: string; onRetry: () => void; busy?: boolean; attempt?: number; testId?: string }) {
  const { t } = useI18n();
  return (
    <section aria-labelledby="page-title" data-testid={testId}>
      <PageHeader title={title} />
      <Banner kind="error">
        <p className="error-state-text" key={attempt}><strong>{t("error.load_failed")}</strong><br />{message}</p>
        <button type="button" className="primary" data-testid="error-retry" aria-busy={busy} aria-disabled={busy} onClick={() => { if (!busy) onRetry(); }}>{t("retry")}</button>
      </Banner>
    </section>
  );
}

/** Retry plumbing for `ErrorState` (F-004 rollout, same behaviour as the chart of accounts): `busy` while the reload runs, `attempt` changes after each finished retry,
 *  and after a Retry that leaves the page ready (`ready`: the data is shown and there is no load error) focus moves to the page heading. Spread the result into `ErrorState`.
 *  Call it unconditionally, above the page's early returns. `load` must handle its own errors (the page loaders set their load-error state). */
export function useLoadRetry(load: () => Promise<unknown>, ready: boolean) {
  const retried = useRef(false);
  const [busy, setBusy] = useState(false);
  const [attempt, setAttempt] = useState(0);
  useEffect(() => {
    if (!retried.current || !ready) return;
    const h = document.getElementById("page-title");
    if (!h) return;
    retried.current = false;
    h.setAttribute("tabindex", "-1");
    h.focus();
  });
  const onRetry = () => {
    retried.current = true;
    setBusy(true);
    void Promise.resolve().then(load).catch(() => undefined).finally(() => { setBusy(false); setAttempt((n) => n + 1); });
  };
  return { busy, attempt, onRetry };
}

/** Shared loading indicator (F-014): a spinner and the status text. With a `title` the page header stays (same structure as `ErrorState`), so the page does not flash empty while it loads. */
export function Loading({ title }: { title?: string } = {}) {
  const { t } = useI18n();
  const status = <p role="status" className="loading"><span className="loading-spinner" aria-hidden="true" />{t("loading")}</p>;
  if (!title) return status;
  return <section aria-labelledby="page-title"><PageHeader title={title} />{status}</section>;
}

/** The one row action of a list (F-018): a plain outlined button in the table cell (View, Open, Edit). The same look on every list; extra props (test ids, aria) pass through. */
export function RowAction({ children, className, type = "button", ...rest }: ButtonHTMLAttributes<HTMLButtonElement>) {
  return <button type={type} className={`row-action${className ? ` ${className}` : ""}`} {...rest}>{children}</button>;
}

interface FieldProps {
  id: string;
  label: string;
  error?: string;
  hint?: string;
  /** On-demand help (R4-7b, D-400): a short explanation behind a help button beside the label. It is always the accessible description; it is shown on click, and always while the field has an error. Use `hint` (always visible) for a consequence the user must see before choosing (irreversible). */
  help?: string;
  /** The label stays the control's accessible name but is not drawn (the surrounding heading or disclosure summary already names the field, R4-7b: no word twice). */
  labelHidden?: boolean;
  required?: boolean;
  /** Id of a message about the whole form (a Banner) that applies to this control as well; appended to aria-describedby. */
  describedBy?: string;
  /** Optional walkthrough anchor (`data-tour`, W4-S2): an attribute only, no behaviour. */
  tour?: string;
  /** Optional field-help id (`data-field-help`, UI slice 6a/7b): an attribute only; Field-level help reads it on focus. */
  fieldHelp?: string;
  /** Semantic width role of the labelled wrapper (XS/S/M/L/XL/Fluid, `fieldSizing.ts`). Omitted: the field keeps its current layout. The control fills the wrapper; width never limits the value. */
  size?: FieldSize;
  children: (aria: { id: string; "aria-invalid": boolean; "aria-describedby"?: string; "aria-required": boolean }) => ReactNode;
}

/** A labelled control with an associated, announced error message (WCAG: label, programmatic error, not colour alone). */
export function Field({ id, label, error, hint, help, labelHidden, required, describedBy, tour, fieldHelp, size, children }: FieldProps) {
  const [helpOpen, setHelpOpen] = useState(false);
  const helpShown = !!help && (helpOpen || !!error);
  const described = [error ? `${id}-error` : null, hint ? `${id}-hint` : null, help ? `${id}-help` : null, describedBy ?? null].filter(Boolean).join(" ") || undefined;
  const labelEl = <label htmlFor={id} className={labelHidden ? "visually-hidden" : undefined}>{label}{required && <span aria-hidden="true" className="required"> *</span>}</label>;
  return (
    <div className={`field${error ? " field-invalid" : ""}`} data-tour={tour} data-field-help={fieldHelp} {...fieldSizeAttrs(size)}>
      {help ? <span className="field-label-row">{labelEl}<FieldHelpButton id={id} label={label} shown={helpShown} open={helpOpen} onToggle={setHelpOpen} /></span> : labelEl}
      {children({ id, "aria-invalid": !!error, "aria-describedby": described, "aria-required": !!required })}
      {hint && <p id={`${id}-hint`} className="hint">{hint}</p>}
      {help && <p id={`${id}-help`} className={helpShown ? "hint" : "visually-hidden"} data-testid={`${id}-help`}>{help}</p>}
      {error && <p id={`${id}-error`} className="field-error">{error}</p>}
    </div>
  );
}

/** The `?` button of a Field with on-demand help (a separate component so a Field without help needs no translation context). Escape closes an opened help. */
function FieldHelpButton({ id, label, shown, open, onToggle }: { id: string; label: string; shown: boolean; open: boolean; onToggle: (open: boolean) => void }) {
  const { t } = useI18n();
  const name = t("form.help_for", { label });
  return (
    <button type="button" className="field-help-btn" aria-expanded={shown} aria-controls={`${id}-help`} aria-label={name} title={name}
      onClick={() => onToggle(!open)} onKeyDown={(e) => { if (e.key === "Escape" && open) { e.stopPropagation(); onToggle(false); } }}>?</button>
  );
}

/**
 * Record header above the tabs (R4-7a/7b; shared by every workbook "Merge into header" screen). The identity fields stay on screen from every tab; the header can be collapsed to a one-line `summary`
 * to give the lines the room (D-400: a button, not a scroll trigger, so a scroll never moves a control under the pointer). The body stays mounted (`hidden`), so typed input is never lost, and it is
 * forced open while the screen shows errors so the error summary can focus a header control.
 */
export function RecordHead({ label, summary, forceOpen, testId, children }: { label: string; summary: ReactNode; forceOpen?: boolean; testId?: string; children: ReactNode }) {
  const { t } = useI18n();
  const [collapsed, setCollapsed] = useState(false);
  const open = !collapsed || !!forceOpen;
  const bodyId = `${testId ?? "record-head"}-body`;
  return (
    <section className={`record-head${open ? "" : " record-head-collapsed"}`} aria-label={label} data-testid={testId}>
      <button type="button" className="record-head-toggle" aria-expanded={open} aria-controls={bodyId} disabled={!!forceOpen}
        aria-label={open ? t("form.header_collapse") : t("form.header_expand")} title={open ? t("form.header_collapse") : t("form.header_expand")} data-testid="record-head-toggle" onClick={() => setCollapsed((c) => !c)}>
        <span aria-hidden="true" className="record-head-chevron" />
      </button>
      {!open && <p className="record-head-summary" data-testid="record-head-summary">{summary}</p>}
      <div id={bodyId} hidden={!open}>{children}</div>
    </section>
  );
}

/** The Note of a record header: a disclosure whose summary names the field (the Field inside uses `labelHidden`, so the word is shown once). The caller keeps `open` (closed until the note has text or an error). */
export function RecordNote({ label, open, onOpenChange, children }: { label: string; open: boolean; onOpenChange: (open: boolean) => void; children: ReactNode }) {
  return (
    <details className="record-note" data-testid="note-disclosure" open={open} onToggle={(e) => onOpenChange(e.currentTarget.open)}>
      <summary>{label}</summary>
      {children}
    </details>
  );
}

/**
 * Prefix for the element ids of the sign-in forms (title, fields). Empty on the sign-in page. The sign-in-again dialog (D-236) is shown while the application shell is
 * still in the document (hidden), and every shell page has its own `page-title` and field ids: an id used twice would let `aria-labelledby` / `aria-describedby` /
 * `<label for>` point at the HIDDEN element, so the dialog gives its forms ids of their own.
 */
export const AuthIdPrefix = createContext("");

interface ConfirmProps {
  /** Prefix for the dialog's own element ids; set when another confirmation may exist in the document at the same time (see AuthIdPrefix). */
  idPrefix?: string;
  title: string;
  message: string;
  confirmLabel: string;
  /** Defaults to "Cancel"; the unsaved-changes dialog uses "Stay". */
  cancelLabel?: string;
  onConfirm: () => void;
  onCancel: () => void;
  /** Keeps the confirm button disabled until required input in `children` is complete (the server validates again). */
  confirmDisabled?: boolean;
  /** Extra content between the message and the buttons (for example a choice). */
  children?: ReactNode;
}

/** Confirmation for sensitive actions. Focus starts on Cancel (the safe choice); Escape cancels. */
export function ConfirmDialog({ idPrefix = "", title, message, confirmLabel, cancelLabel, onConfirm, onCancel, confirmDisabled, children }: ConfirmProps) {
  const { t } = useI18n();
  const cancel = useRef<HTMLButtonElement>(null);
  useEffect(() => cancel.current?.focus(), []);
  return (
    <div className="dialog-backdrop">
      <div role="dialog" aria-modal="true" aria-labelledby={`${idPrefix}confirm-title`} aria-describedby={`${idPrefix}confirm-message`} className="dialog"
        onKeyDown={(e) => { if (e.key === "Escape") onCancel(); }}>
        <h2 id={`${idPrefix}confirm-title`}>{title}</h2>
        <p id={`${idPrefix}confirm-message`}>{message}</p>
        {children}
        <div className="actions">
          <button type="button" ref={cancel} onClick={onCancel}>{cancelLabel ?? t("cancel")}</button>
          <button type="button" className="danger" disabled={confirmDisabled} onClick={onConfirm}>{confirmLabel}</button>
        </div>
      </div>
    </div>
  );
}

/** Maps a failed call to a translated message. Unknown codes fall back to a generic message by status; no server text is ever shown. */
/** The server `total` of a paged list (D-367). A response without it is invalid (shown as an error with Retry): a client never estimates a total, and an understated one would hide rows. */
export function requireTotal(total: unknown): number {
  if (typeof total === "number" && Number.isFinite(total) && total >= 0) return total;
  throw new ApiError(502, "invalid_paging_response");
}

export function errorText(t: (k: string) => string, e: unknown, keyPrefix = "error."): string {
  if (e instanceof ApiError) {
    const specific = `${keyPrefix}${e.code}`;
    const generic = SHARED_SERVICE_ERRORS.has(e.code) ? `error.${e.code}` : specific;     // only the neutral service-refusal texts (messages.errors.ts) are shared; older `error.*` keys are worded for one screen
    const translated = t(specific) !== specific ? t(specific) : t(generic) !== generic ? t(generic) : specific;      // the screen's own wording wins; the shared `error.<code>` text is the fallback
    if (translated !== specific) {
      // a weak password lists which rules it broke (server short codes, translated; an unknown code is never shown raw)
      const rules = e.code === "weak_password" ? (e.details.problems ?? []).map((p) => t(`error.password.${p}`).replace(/^error\.password\..*$/, "")).filter(Boolean) : [];
      return rules.length > 0 ? `${translated} (${rules.join(t("list.separator"))})` : translated;
    }
    if (e.code === "mfa_step_up_cancelled") return t("mfa.step_up.cancelled");                // the action was NOT done: the verification was cancelled or failed
    if (e.code === "mfa_step_up_required") return t("mfa.step_up.required");
    if (e.status === 403) return t("error.forbidden");
    if (e.status === 401) return t("error.session_expired");
    if (e.status === 503) return t("error.company_unavailable");
    return t("error.generic");
  }
  return t("error.network");
}

/** Field refusals by server code. A screen may pass a `scope`: `field.<scope>.<code>` is tried first, then the shared `field.<code>`, so two screens can word the same code differently without colliding in the catalog. */
export function fieldErrors(t: (k: string) => string, e: unknown, scope?: string): Record<string, string> {
  const out: Record<string, string> = {};
  if (e instanceof ApiError) for (const f of e.details.fields ?? []) {
    const scoped = scope ? `field.${scope}.${f.code}` : null;
    const key = `field.${f.code}`;
    out[f.field] = scoped && t(scoped) !== scoped ? t(scoped) : t(key) === key ? t("field.invalid") : t(key);
  }
  return out;
}

/**
 * An error message that follows the interface language (QA-12). A failed call is kept as the failure itself (server code + key prefix) and translated when it is
 * DISPLAYED, so switching the language re-renders a message that is already on screen; a plain string (a client-side message) is kept as given.
 */
export function useFailureText(): { text: string | null; fail: (e: unknown, keyPrefix?: string) => void; set: (text: string | null) => void } {
  const { t } = useI18n();
  const [state, setState] = useState<{ e: unknown; keyPrefix?: string } | string | null>(null);
  const fail = useCallback((e: unknown, keyPrefix?: string) => setState({ e, keyPrefix }), []);
  const set = useCallback((text: string | null) => setState(text), []);
  const text = state === null ? null : typeof state === "string" ? state : errorText(t, state.e, state.keyPrefix);
  return { text, fail, set };
}

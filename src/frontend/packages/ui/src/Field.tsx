import { useState, type ReactNode } from "react";
import { useI18n } from "./i18n";
import { fieldSizeAttrs, type FieldSize } from "./fieldSizing";

/**
 * The shared labelled form control (R4 shared-component consistency, D-435): moved verbatim from `apps/web/src/components.tsx` into `packages/ui` so every client and the design system use ONE
 * implementation. Behaviour, markup, ids and CSS classes are unchanged; `apps/web` re-exports it from `components.tsx`, so no screen import changes.
 */
export interface FieldProps {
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

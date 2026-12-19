import { useI18n } from "@hasm/ui";
import { useEffect, useId, useRef, type InputHTMLAttributes } from "react";

/**
 * QA-012: an application-owned file input whose visible part is localized (the browser's own "Choose File / No file chosen" follows the browser language, not the application's).
 * The real `<input type="file">` stays in the DOM for the label association, forms and tests but is visually hidden and out of the tab order; a real button (keyboard and screen reader
 * operable, standard focus ring) opens the chooser and a status text shows the chosen file name. A cancelled chooser keeps the file already chosen (it never clears the selection).
 * `fieldProps` is what `Field` hands to its control (id, aria-*); `label` is the field's visible label (used in the button's accessible name).
 */
export function LocalizedFileInput({ file, onFile, accept, label, fieldProps, disabled, testId }: {
  file: File | null;
  onFile: (file: File) => void;
  accept?: string;
  label: string;
  fieldProps?: InputHTMLAttributes<HTMLInputElement>;
  disabled?: boolean;
  testId?: string;
}) {
  const { t } = useI18n();
  const input = useRef<HTMLInputElement>(null);
  const nameId = useId();
  // the parent cleared the choice (for example after a successful upload): reset the native control too
  useEffect(() => { if (!file && input.current) input.current.value = ""; }, [file]);
  const describedBy = [fieldProps?.["aria-describedby"], nameId].filter(Boolean).join(" ");
  return (
    <div className="file-input" data-testid={testId}>
      <input {...fieldProps} ref={input} type="file" accept={accept} disabled={disabled} className="visually-hidden" tabIndex={-1} aria-hidden="true"
        onChange={(e) => { const f = e.target.files?.[0]; if (f) onFile(f); }} />
      <button type="button" disabled={disabled} aria-label={`${label}: ${t("u19acct.file_choose")}`} aria-describedby={describedBy} aria-invalid={fieldProps?.["aria-invalid"]}
        onClick={() => { if (input.current) { input.current.value = ""; input.current.click(); } }}>{t("u19acct.file_choose")}</button>
      {" "}<span id={nameId} className="hint" data-testid={testId ? `${testId}-name` : undefined}><bdi dir="auto">{file ? file.name : t("u19acct.file_none")}</bdi></span>
    </div>
  );
}

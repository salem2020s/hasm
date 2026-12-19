import { useEffect, useRef, useState, type InputHTMLAttributes } from "react";

export interface FileInputProps extends Omit<InputHTMLAttributes<HTMLInputElement>, "type" | "value" | "onChange" | "multiple"> {
  /** Called with the chosen file (or null when the choice is cleared). The caller may reject the file and call `reset` through the `resetKey` prop. */
  onFile: (file: File | null) => void;
  /** Translated text of the visible button and of the "nothing chosen" state: the native control draws both in the browser's language. */
  chooseLabel: string;
  noFileLabel: string;
  /** Changing the key clears the selection in place (a rejected file); the native element and its focus are kept. */
  resetKey?: string | number;
}

/**
 * Labelled file control (Q-L39, QL34-M3). The native control is kept (its label, focus, keyboard and drop behaviour, `accept`), stretched invisibly over a face whose button text and file-name text
 * come from the app's catalogue, so Arabic screens show no English "Choose File / No file chosen". The focus ring is drawn on the face. API-additive; the native input keeps the Field's id,
 * so the label, `aria-describedby` and `aria-invalid` of `Field` apply unchanged.
 */
export function FileInput({ onFile, chooseLabel, noFileLabel, resetKey, className, ...rest }: FileInputProps) {
  const [name, setName] = useState<string | null>(null);
  const ref = useRef<HTMLInputElement>(null);
  // A changed resetKey clears the selection IN PLACE (the element is kept, so keyboard focus stays on the control after a rejected file).
  useEffect(() => { if (ref.current) ref.current.value = ""; setName(null); }, [resetKey]);
  return (
    <span className="file-input">
      <input {...rest} ref={ref} type="file" className={`file-input-native${className ? ` ${className}` : ""}`} onChange={(e) => { const f = e.target.files?.[0] ?? null; setName(f ? f.name : null); onFile(f); }} />
      <span className="file-input-face" aria-hidden="true"><span className="file-input-button">{chooseLabel}</span><span className="file-input-name" dir="auto">{name ?? noFileLabel}</span></span>
    </span>
  );
}

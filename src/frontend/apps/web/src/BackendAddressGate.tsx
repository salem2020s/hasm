import { Field, useI18n } from "@hasm/ui";
import { useCallback, useEffect, useMemo, useState, type FormEvent, type ReactNode } from "react";
import { AuthLayout } from "./App";
import { validateBackendAddress } from "./backendAddress";
import { Banner, Loading } from "./components";
import { BackendChangeContext } from "./backendContext";
import { apiBaseUrl, configureApiBaseUrl } from "./config";
import { readStoredBackendOrigin, storeBackendOrigin } from "./desktopBackend";
import { isTauri } from "./platform";

/**
 * 4.5 E10 (Q-DSK-002): the Windows desktop client asks for its server address on first run. The dialog and the validation are shared and business-neutral; only the
 * storage is the desktop adapter (desktopBackend.ts). The web build and a desktop with a stored address render the children at once, unchanged.
 */
export function BackendAddressGate({ children }: { children: ReactNode }) {
  const desktop = isTauri();
  const [state, setState] = useState<"checking" | "ask" | "ready">(desktop ? "checking" : "ready");
  const [changing, setChanging] = useState(false);
  const [stored, setStored] = useState<string | null>(null);
  const [unavailable, setUnavailable] = useState(false);
  useEffect(() => {
    if (!desktop) return;
    let live = true;
    readStoredBackendOrigin().then(
      (origin) => { if (!live) return; if (origin) { configureApiBaseUrl(origin); setStored(origin); setState("ready"); } else setState("ask"); },
      () => { if (live) { setUnavailable(true); setState("ask"); } },
    );
    return () => { live = false; };
  }, [desktop]);
  const change = useCallback(() => { setChanging(true); setState("ask"); }, []);
  const cancel = useCallback(() => { setChanging(false); setState("ready"); }, []);
  const ctx = useMemo(() => (stored ? { current: stored, change } : null), [stored, change]);
  if (state === "ready") return <BackendChangeContext.Provider value={ctx}>{children}</BackendChangeContext.Provider>;
  if (state === "checking") return <AuthLayout language={false}><Loading /></AuthLayout>;
  return <AuthLayout><BackendAddressForm unavailable={unavailable} initial={changing ? apiBaseUrl : ""} onCancel={changing ? cancel : undefined} /></AuthLayout>;
}

function BackendAddressForm({ unavailable, initial, onCancel }: { unavailable: boolean; initial: string; onCancel?: () => void }) {
  const { t } = useI18n();
  const [value, setValue] = useState(initial);
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [saveFailed, setSaveFailed] = useState(false);
  const submit = useCallback(async (e: FormEvent) => {
    e.preventDefault();
    setSaveFailed(false);
    const r = validateBackendAddress(value);
    if (!r.ok) { setError(`backend.error.${r.code}`); return; }
    setError(null);
    setSaving(true);
    try { await storeBackendOrigin(r.origin); } catch { setSaveFailed(true); setSaving(false); }   // on success the native layer restarts the application
  }, [value]);
  return (
    <form onSubmit={submit} noValidate aria-labelledby="backend-title" data-testid="backend-address-form">
      <h1 id="backend-title" className="auth-title">{t("backend.title")}</h1>
      <p>{t("backend.intro")}</p>
      {unavailable && <Banner kind="error" testId="backend-unavailable">{t("backend.error.unavailable")}</Banner>}
      {saveFailed && <Banner kind="error" testId="backend-save-failed">{t("backend.error.save_failed")}</Banner>}
      <Field id="backend-address" size="Fluid" label={t("backend.label")} hint={t("backend.hint")} required error={error ? t(error) : undefined}>
        {(p) => <input {...p} type="url" dir="ltr" inputMode="url" autoComplete="off" spellCheck={false} autoFocus value={value} onChange={(e) => setValue(e.target.value)} />}
      </Field>
      <button type="submit" className="primary block" disabled={saving}>{saving ? t("backend.saving") : t("backend.connect")}</button>
      {onCancel && <button type="button" className="block" disabled={saving} onClick={onCancel} data-testid="backend-cancel">{t("cancel")}</button>}
    </form>
  );
}

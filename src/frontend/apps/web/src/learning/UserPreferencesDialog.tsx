import { LANGUAGE_REGISTRY, LEARNING_PREFERENCES, findLanguage, useI18n } from "@hasm/ui";
import { useEffect, useId, useRef, type KeyboardEvent } from "react";
import { useReadOnlyAuth } from "../readOnlyAuth";
import { useLearningSettings } from "./settings";

const FOCUSABLE = "button:not([disabled]), input:not([disabled]), [href], [tabindex]:not([tabindex='-1'])";

/**
 * User preferences (UI slice 6a): shows who is signed in and the four independent learning choices as native switches (checkbox with the switch role). A change applies immediately and is saved in the
 * background; closing the dialog changes nothing else. It is a modal dialog that keeps focus inside, closes with Escape or the button, and returns focus to whatever opened it. It never touches the page
 * behind it (no remount, no input, selection or query change). Identical on Web and Desktop.
 */
export function UserPreferencesDialog() {
  const { t, locale, requestedLocale, setLocale } = useI18n();
  const auth = useReadOnlyAuth();
  const { settings, set, preferencesOpen, closePreferences } = useLearningSettings();
  const root = useRef<HTMLDivElement>(null);
  const opener = useRef<HTMLElement | null>(null);
  const title = useId();
  const intro = useId();
  useEffect(() => {
    if (!preferencesOpen) return;
    opener.current = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    // The page behind a modal dialog is inert (no focus, pointer or keyboard), like the other modals; it is not touched otherwise (no remount, input and selection stay).
    const shell = document.querySelector<HTMLElement>(".app-shell");
    shell?.setAttribute("inert", "");
    root.current?.querySelector<HTMLElement>("input")?.focus();
    return () => {
      shell?.removeAttribute("inert"); const el = opener.current; opener.current = null; requestAnimationFrame(() => { if (el?.isConnected) el.focus(); }); };
  }, [preferencesOpen]);
  if (!preferencesOpen) return null;
  const onKey = (e: KeyboardEvent) => {
    if (e.key === "Escape") { e.preventDefault(); e.stopPropagation(); closePreferences(); return; }
    if (e.key !== "Tab") return;
    const items = Array.from(root.current?.querySelectorAll<HTMLElement>(FOCUSABLE) ?? []);
    if (items.length === 0) return;
    const first = items[0]!; const last = items[items.length - 1]!;
    if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
    else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
  };
  return (
    <div className="dialog-backdrop" data-testid="user-preferences-backdrop">
      <div ref={root} role="dialog" aria-modal="true" aria-labelledby={title} aria-describedby={intro} className="dialog prefs-dialog" data-testid="user-preferences" onKeyDown={onKey}>
        <h2 id={title}>{t("pref.user.title")}</h2>
        {auth.user?.displayName && <p className="prefs-user" data-testid="prefs-user">{t("pref.user.signed_in", { name: auth.user.displayName })}</p>}
        <fieldset className="prefs-group" data-testid="learning-preferences">
          <legend>{t("pref.learning.group")}</legend>
          <p id={intro} className="prefs-intro">{t("pref.learning.intro")}</p>
          {LEARNING_PREFERENCES.map(([name]) => (
            <div key={name} className="prefs-row">
              <label className="prefs-switch">
                <input type="checkbox" role="switch" checked={settings[name]} aria-describedby={`${title}-${name}`} data-testid={`learning-switch-${name}`} onChange={(e) => set(name, e.currentTarget.checked)} />
                <span>{t(`pref.learning.${name}`)}</span>
              </label>
              <p id={`${title}-${name}`} className="prefs-hint">{t(`pref.learning.${name}.hint`)}</p>
            </div>
          ))}
        </fieldset>
        {/* Interface language: registry-driven, BUNDLED languages only; the choice is the same one the top-bar switch makes (device key `hasm.locale`, per-user sync of ar/en as before), no server contract change. */}
        <fieldset className="prefs-group" data-testid="language-preferences">
          <legend>{t("pref.language.group")}</legend>
          <p id={`${title}-lang`} className="prefs-intro">{t("pref.language.intro")}</p>
          {LANGUAGE_REGISTRY.filter((l) => l.bundled).map((l) => (
            <div key={l.code} className="prefs-row">
              <label className="prefs-switch">
                <input type="radio" name="ui-language" value={l.code} checked={requestedLocale === l.code} aria-describedby={`${title}-lang`} data-testid={`language-option-${l.code}`} onChange={() => setLocale(l.code)} />
                <span lang={l.code} dir={l.direction}>{l.nativeName}</span>
              </label>
            </div>
          ))}
          {requestedLocale !== locale && (
            <p className="prefs-hint" role="status" data-testid="language-fallback">{t("pref.language.fallback", { requested: findLanguage(requestedLocale)?.nativeName ?? requestedLocale, effective: findLanguage(locale)?.nativeName ?? locale })}</p>
          )}
        </fieldset>
        <div className="actions">
          <button type="button" className="primary" data-testid="user-preferences-close" onClick={closePreferences}>{t("pref.close")}</button>
        </div>
      </div>
    </div>
  );
}

import { useI18n, contentLanguageOf } from "@hasm/ui";
import { Suspense, lazy, useEffect, useState } from "react";
import { LearningContent } from "./LearningMode";
import { FIELD_HELP_PAGE_IDS, pageIdForRoute } from "./registry";
import type { FieldHelpEntry } from "./fieldHelp";
import { useRoute } from "../router";
import { useLearningSettings } from "./settings";

// The procedure engine host is a lazy chunk requested ONLY while Interactive guided assistance is on (UI slice 7a-1).
const GuidedHost = lazy(() => import("./assistant/GuidedHost"));

/** The element attribute that marks a field as one that has help: `data-field-help="<stable field id>"`. Help content for fields arrives with the educational content slice (6b). */
export const FIELD_HELP_ATTRIBUTE = "data-field-help";

/**
 * Focus subscription of Field-level help (UI slice 6a): while `enabled` the document's `focusin` is observed and the id of the focused supported field is reported; when disabled NOTHING is attached.
 * Only focus is observed: no change, input, validation or progress event, and no value is ever read.
 */
export function useFocusedHelpField(enabled: boolean): string | null {
  const [field, setField] = useState<string | null>(null);
  useEffect(() => {
    if (!enabled) { setField(null); return; }
    const onFocus = (e: FocusEvent) => {
      const el = e.target instanceof Element ? e.target.closest(`[${FIELD_HELP_ATTRIBUTE}]`) : null;
      setField(el?.getAttribute(FIELD_HELP_ATTRIBUTE) ?? null);
    };
    document.addEventListener("focusin", onFocus);
    return () => { document.removeEventListener("focusin", onFocus); setField(null); };
  }, [enabled]);
  return field;
}

/** Lives inside the guided section only, so the route is read (and the chunk requested) only while guided assistance is on. */
function GuidedSlot({ active }: { active: boolean }) {
  const { t, locale } = useI18n();
  const pageId = pageIdForRoute(useRoute());
  return <Suspense fallback={null}><GuidedHost pageId={pageId} t={t} lang={contentLanguageOf(locale) === "en" ? "en" : "ar"} active={active} /></Suspense>;
}

/** The field-help text of the focused field (UI slice 7b). The bilingual content is its own lazy module, requested the first time a field is focused while Field-level help is on. */
function FieldHelp() {
  const { t, locale } = useI18n();
  const pageId = pageIdForRoute(useRoute());
  const field = useFocusedHelpField(true);
  const [content, setContent] = useState<typeof import("./fieldHelp") | null>(null);
  useEffect(() => {
    if (field === null || content) return;
    let live = true;
    void import("./fieldHelp").then((m) => { if (live) setContent(m); }, () => undefined);
    return () => { live = false; };
  }, [field, content]);
  const lang = contentLanguageOf(locale) === "en" ? "en" : "ar";
  const entry: FieldHelpEntry | undefined = content?.fieldHelpFor(pageId, field);
  const hasHelp = !!pageId && FIELD_HELP_PAGE_IDS.includes(pageId);
  return (
    <section className="assist-section" data-testid="assist-field-help" aria-labelledby="assist-field-title">
      <h3 id="assist-field-title">{t("assist.field")}</h3>
      {entry
        ? <div role="status" data-testid="assist-field-state" data-field={field ?? undefined} lang={lang} dir={lang === "ar" ? "rtl" : "ltr"}><p className="assist-field-name"><strong>{entry.title[lang]}</strong></p><p>{entry.text[lang]}</p></div>
        : <p role="status" data-testid="assist-field-state">{hasHelp ? t("assist.field_idle") : t("assist.field_none")}</p>}
    </section>
  );
}

/**
 * The body of the Learning slot (UI slice 6a). What it shows follows the user's own choices, each independent: lessons (the lazy lesson chunk, requested ONLY when Learning Mode is on), the guided
 * assistance state (the procedure engine arrives in slice 7a: nothing is subscribed here), and Field-level help (a focus subscription, only while on). With every choice off it only says so and offers the
 * preferences. It reads no business data and takes no part in saving, validation or permissions.
 */
/** `active`: this tab is the one shown. Field help listens to focus only while the panel is actually visible (a panel hidden behind another tab is inactive). */
export function AssistanceContent({ active = true }: { active?: boolean }) {
  const { t } = useI18n();
  const { settings, openPreferences } = useLearningSettings();
  const none = !settings.mode && !settings.guided && !settings.fieldHelp;
  return (
    <div className="assist" data-testid="assistance-panel">
      {none && (
        <div data-testid="assist-off">
          <p>{t("assist.off")}</p>
          <button type="button" onClick={openPreferences} data-testid="assist-open-prefs">{t("assist.open_prefs")}</button>
        </div>
      )}
      {settings.fieldHelp && active && <FieldHelp />}
      {settings.guided && (
        <section className="assist-section" data-testid="assist-guided" aria-labelledby="assist-guided-title">
          <h3 id="assist-guided-title">{t("assist.guided")}</h3>
          <GuidedSlot active={active} />
        </section>
      )}
      {settings.mode && <LearningContent />}
    </div>
  );
}

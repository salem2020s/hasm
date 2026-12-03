import { I18nProvider, PREFERENCE_KEYS, PreferenceStoreProvider, createMemoryPreferenceStore } from "@hasm/ui";
import { AssistanceContent } from "../learning/AssistancePanel";
import { LearningSettingsProvider } from "../learning/settings";
import type { Tour } from "../learning/tours";
import { catalog } from "../messages";
import { HelpMenu } from "../tours/HelpMenu";
import { TourOffer } from "../tours/TourOffer";
import { TourProvider } from "../tours/TourContext";

/** Shared fixtures of the learning-preference tests (UI slice 6a). The test files mock `./auth` themselves (a mock cannot be shared). */
export const NAMES = ["mode", "guided", "fieldHelp", "firstVisit"] as const;
export const KEY = { mode: PREFERENCE_KEYS.learningMode, guided: PREFERENCE_KEYS.learningGuided, fieldHelp: PREFERENCE_KEYS.learningFieldHelp, firstVisit: PREFERENCE_KEYS.learningFirstVisit };
export type Combo = Record<(typeof NAMES)[number], boolean>;
export const COMBOS: Combo[] = Array.from({ length: 16 }, (_, i) => ({ mode: !!(i & 1), guided: !!(i & 2), fieldHelp: !!(i & 4), firstVisit: !!(i & 8) }));
export const label = (c: Combo) => NAMES.map((n) => `${n}=${c[n] ? "on" : "off"}`).join(" ");
export const seed = (c: Partial<Combo>) => Object.fromEntries(NAMES.filter((n) => c[n] !== undefined).map((n) => [KEY[n], c[n]]));

const L = (ar: string, en: string) => ({ ar, en });
export const tour: Tour = { id: "t.journal", pageId: "accounting.journal", featureId: "journal-entries", contentVersion: 1, appliesFrom: "1.0.0", sources: ["fixture"], title: L("إدخال قيد", "Journal entry"), steps: [{ target: "date", title: L("التاريخ", "Date"), body: L("اختر التاريخ", "Pick the date") }] };
export function Harness({ store, tours }: { store: ReturnType<typeof createMemoryPreferenceStore>; tours?: Tour[] }) {
  return (
    <I18nProvider catalog={catalog} defaultLocale="en">
      <PreferenceStoreProvider store={store}>
        <LearningSettingsProvider>
          <TourProvider tours={tours}>
            <HelpMenu />
            <TourOffer />
            <input data-tour="date" data-field-help="journal.date" aria-label="date" />
            <input aria-label="plain" />
            <AssistanceContent />
          </TourProvider>
        </LearningSettingsProvider>
      </PreferenceStoreProvider>
    </I18nProvider>
  );
}


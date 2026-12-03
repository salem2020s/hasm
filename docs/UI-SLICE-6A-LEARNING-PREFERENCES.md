# UI slice 6a: the four per-user learning preferences

Decision record: D-368 (`docs/DECISIONS.md`). Baseline: the Codex "HASM Revision 3 Final" package (`LEARNING-PREFERENCES.txt`, the preferences dialog and screenshots), reimplemented on the HASM architecture. Status: implemented in the slice 6a PR, NOT MERGED; an independent security review (preferences, cache isolation) is required before merge.

## What the user gets
Four independent, authenticated, per-user choices, **all OFF for a new user**, each its own boolean:

| Choice (EN / AR) | Registry key | Cache key | Effect |
|---|---|---|---|
| Contextual Learning Mode / وضع التعلّم السياقي | `learningMode` | `learning.mode` | lessons, examples, searchable help (the lazy lesson chunk) |
| Interactive guided assistance / المساعدة التفاعلية الموجّهة | `learningGuided` | `learning.guided` | guided-assistance state in the panel; the procedure engine is slice 7a, so nothing is subscribed yet |
| Field-level contextual help / تعليمات الحقول السياقية | `learningFieldHelp` | `learning.fieldHelp` | a `focusin` subscription only while on; shows the focused supported field (`data-field-help="<id>"`); field help content arrives with slice 6b |
| First-visit walkthrough suggestions / اقتراحات الجولة عند أول زيارة | `learningFirstVisit` | `learning.firstVisit` | the quiet `TourOffer`; "Show me" runs the existing tour, "Not now" dismisses it |

View menu: "Learning preferences…" and "User preferences…" open one modal dialog (`UserPreferencesDialog`): the signed-in display name, a fieldset with the four native switches (checkbox, `role="switch"`) with a hint each, and Close. Focus starts on the first switch, stays inside, Escape closes, focus returns to the opener. Changes apply immediately and are saved in the background. The Learning slot (View, Learning Mode) keeps toggling the region; its body follows the choices (see below).

## Architecture
- Server: four `PBool` entries in `UserPreferenceRegistry` (16 bytes, global scope). **No migration**: system migration 0043 constrains only the key pattern `^[a-z][A-Za-z0-9]{0,63}$` (so the proposed dotted names are impossible) and the value size. Unit tests: key list, scope, validation.
- Shared frontend (`packages/ui`): `PREFERENCE_KEYS.learning*`, `LEARNING_PREFERENCES`, a generic boolean mapping in `ServerPreferenceStore` (`put` for both true and false, `delete` only when the local value is absent), the client mirror of the registry validation. The existing write-through cache, If-Match 412 handling, offline pending list, sign-out wipe and different-user wipe are reused unchanged.
- Web/Desktop app (one implementation): `learning/settings.tsx` (provider, migration), `learning/UserPreferencesDialog.tsx`, `learning/AssistancePanel.tsx` (panel body and the focus hook), `TourOffer` gating, `TourProvider` lazy tour chunk, `HelpMenu`.
- The provider holds only the four booleans and the dialog flag; a change re-renders its consumers, never the page. Nothing here is read by a save, validation, permission or accounting path.

## Behaviour changes for existing users (precise)
1. Users with no stored choice: all four OFF. The Learning slot body no longer shows lessons unless Contextual Learning Mode is on; with all of lessons, guided and field help off it says that optional assistance is off and offers the preferences.
2. The `TourOffer` is no longer shown to every user for every undismissed tour; only with First-visit suggestions on. Dismissed tour ids are untouched and still suppress the offer.
3. Existing explicit opt-in: a user whose cache holds `workspace.panels.learning: true` gets Learning Mode ON (one explicit server-saved value) after the first successful preference load following the deployment; nothing else is written. The panel flag is device-local and wiped at sign-out, so a user who signed out before the deployment simply has all four OFF.
4. The Help menu (explicit request) is unchanged except: it is offered on the pages that have a walkthrough (a static list, checked against the real tours by a test), the tour content loads when it is first opened, and for a user for whom no tour can be shown it says so instead of being hidden.
5. Lesson and tour content were previously pulled into the main bundle by the shell (`pageIdForRoute` lived in the content index). It is now a registry function; `LearningPanel` and `tours` are separate chunks (verified in the production build).

## Deviations from the package
- Persistence is the HASM server registry plus the device-local cache, not prototype `localStorage` by sample subject; there is no sample-user switcher.
- The package records an offer when it is displayed. Not adopted (O-2, D-368 d): displaying records nothing; only the stable tour id of an answered offer is stored through `workspace.tours`.
- Server key names are camelCase (the 0043 CHECK); the specification's dotted names remain the cache keys.
- Two View entries open one dialog (the package has a View quick entry and a separate dialog).
- Field help and guided assistance are infrastructure stubs by design: their content and procedure engine are slices 6b and 7a.
- Not implemented: cross-tab live synchronization of the cache (the store has no storage-event channel; another device's change is picked up at the next load or conflict, as for every other preference).

## Tests (see the PR for counts)
Backend `UserPreferenceRegistryTests`; `LearningPreferenceStore.test.ts` (mapping, validation, round trip, If-Match conflict, two users, offline); `learningCombinations.test.tsx` (all 16 combinations, migration, O-2); `learningLazy*.test.tsx` (one scenario per file: nothing requested when off; lessons only with Learning Mode; tours only with First-visit or Help); `learningPreferences.test.tsx` (dialog, independence, state preservation without remount, reset keeps choices, EN/AR, server store: sign-in, conflict, two users, offline); existing panel/tour tests now opt in explicitly; Playwright mock registry accepts the keys; QA screens `learning-preferences` (EN/AR at 1920x1080, 1366x768, 960x600).

## Decision basis for existing users (O-1, O-2)
Decided autonomously under the standing authorization D-048 and recorded as D-368 and in the owner-decision register entry OWNER-2026-12-02-DESIGN-R3-O1-O2 of docs/INTEGRATION-STATUS.md: routine, reversible, configurable, presentation-only default with no accounting effect. The owner may override at any time; the revert points are `read()` and `LEARNING_OFF` in settings.tsx and the gating in AssistancePanel.tsx and TourOffer.tsx. The question is not re-asked.

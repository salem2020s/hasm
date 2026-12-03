/**
 * The registry of walkthrough anchors (W4-S2). A tour step may only point at an id listed here; each id is carried by a `data-tour="<id>"` attribute in a screen
 * (an attribute only, no behaviour). A component test renders the screens and checks that every id is present, so a refactor cannot silently orphan a tour.
 */
export const TOUR_TARGETS = [
  "journal.new", "journal.date", "journal.description", "journal.lines", "journal.add-line", "journal.balance", "journal.save-draft", "journal.submit", "journal.post",
  "account.new", "account.code", "account.name-ar", "account.name-en", "account.parent", "account.type", "account.nature", "account.group", "account.currency-policy", "account.save",
] as const;
export type TourTargetId = (typeof TOUR_TARGETS)[number];

/**
 * Anchors carried by a `data-tour` attribute that only the guided procedures (UI slice 7b) point at: no walkthrough step uses them, so they are NOT part of `TOUR_TARGETS` (a test keeps every tour target in use).
 * Same attribute, same lookup (`learning/assistant/highlight.ts`); `journalAssist.test.tsx` checks that the journal screen carries each one.
 */
export const ASSIST_TARGETS = ["journal.line-account", "journal.line-debit", "journal.line-credit", "journal.difference"] as const;
export type AssistTargetId = (typeof ASSIST_TARGETS)[number];

/**
 * Guided-procedure anchors that live inside a TAB of an editor (Revision 4, R4-4). The editor declares the owning tab beside the anchor (`OpenDocument.locate`), and Locate reveals that tab before focusing.
 * `learning/assistant/locate.test.ts` ("cross-tab anchors") checks that the screen source declares each one with its owning tab; `cashAccountsLocate.test.tsx` exercises the real reveal.
 */
export const CROSS_TAB_TARGETS = ["cash.bank-name"] as const;

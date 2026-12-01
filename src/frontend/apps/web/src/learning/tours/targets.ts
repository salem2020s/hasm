/**
 * The registry of walkthrough anchors (W4-S2). A tour step may only point at an id listed here; each id is carried by a `data-tour="<id>"` attribute in a screen
 * (an attribute only, no behaviour). A component test renders the screens and checks that every id is present, so a refactor cannot silently orphan a tour.
 */
export const TOUR_TARGETS = [
  "journal.new", "journal.date", "journal.description", "journal.lines", "journal.add-line", "journal.balance", "journal.save-draft", "journal.submit", "journal.post",
  "account.new", "account.code", "account.name-ar", "account.name-en", "account.parent", "account.type", "account.nature", "account.group", "account.currency-policy", "account.save",
] as const;
export type TourTargetId = (typeof TOUR_TARGETS)[number];

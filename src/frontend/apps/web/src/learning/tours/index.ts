import type { Tour } from "./types";

/**
 * The walkthroughs bundled with the application (offline: static data). W4-S1 ships the engine only; the two approved tours (journal entry, add an account) are W4-S2 and are added here and nowhere else.
 * Until then the list is empty, so no Help entry and no offer is shown (no placeholder).
 */
export const TOURS: readonly Tour[] = [];
export type { Tour, TourStep } from "./types";

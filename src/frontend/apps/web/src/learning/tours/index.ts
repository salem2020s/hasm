import { accountsTour } from "./accounts";
import { journalTour } from "./journal";
import type { Tour } from "./types";

/**
 * The walkthroughs bundled with the application (offline: static data). Exactly the two approved tours (W4-S2): a journal entry and adding an account. A tour is added here and nowhere else,
 * and only with a recorded independent accounting-content review (A29).
 */
export const TOURS: readonly Tour[] = [journalTour, accountsTour];
export type { Tour, TourStep } from "./types";
export { TOUR_TARGETS, type TourTargetId } from "./targets";

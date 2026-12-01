import type { L, PageId } from "../types";

/**
 * Walkthrough content model (W4-S1). DATA ONLY. A tour is an optional, dismissible, restartable sequence of step popovers anchored to stable `data-tour` ids.
 * A tour only points at controls and explains them: it NEVER clicks, submits, posts, approves or deletes, and it stores no progress (D-285; owner decision 2026-12-01).
 */
export interface TourStep {
  /** The `data-tour` id of the control the step points at. */
  target: string;
  title: L<string>;
  body: L<string>;
  /** A step whose control needs a permission the user lacks is skipped, never described as available. */
  requiresPermission?: string;
}

export interface Tour {
  id: string;
  pageId: PageId;
  title: L<string>;
  steps: readonly TourStep[];
}

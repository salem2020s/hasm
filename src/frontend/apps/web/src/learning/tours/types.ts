import type { FeatureId, L, PageId } from "../types";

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
  /** The implemented feature the tour explains (a `FEATURES` id; the content check requires it to exist and be implemented). */
  featureId: FeatureId;
  /** Bumped whenever the wording changes, so the accounting-content review (A29) can be tied to a version. */
  contentVersion: number;
  /** First release in which the described screen exists (semantic version). */
  appliesFrom: string;
  /** What the wording is taken from (SRS sections, docs, decision ids); never a new rule. */
  sources: readonly string[];
  title: L<string>;
  steps: readonly TourStep[];
}

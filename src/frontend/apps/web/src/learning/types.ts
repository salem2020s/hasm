/**
 * Learning Mode content model (W3-S1, D-285). DATA ONLY: no JSX and no rendering concern lives here or in the content files.
 * Offline by construction: content is bundled with the application; nothing here fetches, calls an external service or reports usage.
 * Permanently excluded (D-285): academy, courses, exams, progress tracking, sandbox or any learning-management concept.
 */
/** Supported content languages. A language is added by extending this list; the content checks then require it everywhere. */
export const CONTENT_LANGS = ["ar", "en"] as const;
export type ContentLang = (typeof CONTENT_LANGS)[number];
/** One value per supported language. */
export type L<T> = Record<ContentLang, T>;

/** Stable page id (never a route path, so a route rename does not orphan content). */
export type PageId = string;
export type FeatureId = string;
export type GlossaryId = string;

/** Edition availability of a feature: Learning Mode itself is available in Trial and commercial editions (D-285). */
export type Edition = "trial" | "commercial";

export interface FeatureDef {
  id: FeatureId;
  /** True only when the feature exists in the application today. Content for a non-implemented feature is refused by the checks. */
  implemented: boolean;
  /** First release version in which the feature is available (semantic version). */
  minVersion: string;
  /** Editions in which the feature can be used; an edition missing here is described as unavailable, never as usable. */
  editions: readonly Edition[];
  /** Pages that expose the feature. */
  pageIds: readonly PageId[];
}

/** Page registry row: stable id -> route path in App.tsx and the permission rule the route enforces (checked against the route table). */
export interface PageDef {
  id: PageId;
  route: string;
  /** Must equal the route's own permission rule: `permission`, `anyScope` or one entry of `anyOf`. Link visibility = can() on this id. */
  permission: string;
  /** True when the route admits ANY grant of the permission (even for a single branch): the link check must use canAny, not can. */
  anyScope?: boolean;
  /** When true a route that exists must have assistance content (the check fails otherwise). */
  assistanceRequired: boolean;
}

export interface GlossaryTerm {
  id: GlossaryId;
  term: L<string>;
  /** One short definition. */
  definition: L<string>;
}

/** A worked example. When `lines` is present the checks verify debits equal credits exactly (decimal strings, no floating point). */
export interface ExampleLine { account: L<string>; debit?: string; credit?: string }
export interface WorkedExample {
  title: L<string>;
  story: L<string>;
  currency?: string;
  lines?: readonly ExampleLine[];
  /** Short statement of the effect, e.g. on expenses and cash. */
  effect?: L<string>;
}

export interface RelatedLink { pageId: PageId; label?: L<string> }

/** Standard structure of one page's assistance. Short text is the default view; `details` is the expandable part. */
export interface PageAssistance {
  pageId: PageId;
  featureId: FeatureId;
  /** 'available' only when the feature is implemented and the route exists. */
  availability: "available" | "unavailable";
  contentVersion: number;
  /** Release version from which the described behaviour applies. */
  appliesFrom: string;
  /** SRS sections, decision ids or phase documents the reviewer checks the text against. */
  sources: readonly string[];
  what: L<string>;
  why: L<string>;
  when: L<string>;
  /** How to do it in HASM: ordered short steps. */
  how: L<readonly string[]>;
  example: WorkedExample;
  mistakes: L<readonly string[]>;
  tips: L<readonly string[]>;
  terms: readonly GlossaryId[];
  related: readonly RelatedLink[];
  /** Optional expandable paragraphs. */
  details?: L<readonly string[]>;
  /** Review record of the text (UI slice 7b). `UNREVIEWED` with EMPTY reviewer fields until an independent accounting-aware and bilingual editorial review is recorded; a name is never invented. */
  review?: ContentReview;
}

export interface ContentReview {
  status: "UNREVIEWED" | "REVIEWED";
  accountingReviewer: string;
  editorialReviewer: string;
  reviewedOn: string;
}

/** Default-view text limits (characters). Enforced by the content checks. */
export const LIMITS = { short: 280, item: 220, items: 7, detail: 700, details: 6, term: 60, definition: 240 } as const;

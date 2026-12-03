import type { AssistantEvent, DocumentRef } from "./events";

/**
 * The pure procedure engine (UI slice 7a-1, D-370): a reducer with no timers, no DOM, no I/O. The session (`session.ts`) feeds it deterministic events and applies the result.
 * Nothing here can save, submit, post or edit a document: it only decides which guidance step is current.
 */

export interface StepDef {
  readonly id: string;
  /** Stable registered target to highlight. */
  readonly target: string;
  /** The ONE event kind (and optionally target) that verifies this step. Labels, text and row position are never compared. */
  readonly accepts: { readonly type: AssistantEvent["type"]; readonly target?: string };
  /** Document statuses in which the step applies; omitted = every status. A document outside them ends the procedure ("status_not_applicable"). */
  readonly statuses?: readonly string[];
  /** Pure extra predicate on the matching event (for example a domain outcome code). */
  readonly verify?: (e: Readonly<AssistantEvent>) => boolean;
  /** A success step that needs a request identity (a save): an event without `requestId` cannot verify it. */
  readonly requiresRequestId?: boolean;
}
export interface ProcedureDef { readonly id: string; readonly pageId: string; readonly steps: readonly StepDef[] }

export type StepOutcome = "pending" | "verified" | "skipped";
export type Phase = "active" | "paused" | "completed" | "completedWithSkips" | "dismissed" | "ended";
export type EndReason = "target_missing" | "status_not_applicable" | "revision_conflict" | "document_closed" | "assistance_disabled" | "scope_changed";
/** Why a paused procedure cannot continue yet (resume revalidated and found the target missing). */
export type Blocked = "target_missing";

/** `closed`: the document is no longer open (the adapter has no projection); resume and restart then END the procedure whatever the step statuses are. */
export interface Snapshot { readonly status: string; readonly revision?: number; readonly targetPresent: boolean; readonly closed?: boolean }

export interface State {
  readonly phase: Phase;
  readonly procedure: ProcedureDef;
  readonly doc: DocumentRef;
  readonly status: string;
  readonly revision: number | undefined;
  readonly cursor: number;
  readonly outcomes: readonly StepOutcome[];
  /** `type|requestId` keys already applied (bounded), for duplicate detection: the same id on a DIFFERENT kind of event (a rejection, a context change) is not a duplicate of the save success. */
  readonly seen: readonly string[];
  /** The last validation rejection of the CURRENT step (recovery guidance); cleared when the step changes. */
  readonly rejection: { readonly target: string | undefined; readonly code: string | undefined } | undefined;
  readonly blocked: Blocked | undefined;
  readonly endReason: EndReason | undefined;
}

export type Action =
  | { type: "event"; event: Readonly<AssistantEvent> }
  | { type: "pause" }
  | { type: "resume"; snapshot: Snapshot }
  | { type: "skip" }
  | { type: "restart"; snapshot: Snapshot }
  | { type: "dismiss" }
  | { type: "end"; reason: EndReason };

export const SEEN_LIMIT = 64;

export const isFinished = (s: State): boolean => s.phase === "completed" || s.phase === "completedWithSkips" || s.phase === "dismissed" || s.phase === "ended";
export const currentStep = (s: State): StepDef | undefined => (s.phase === "active" || s.phase === "paused" ? s.procedure.steps[s.cursor] : undefined);
/** The target to highlight: only while ACTIVE (paused and finished procedures highlight nothing). */
export const targetOf = (s: State): string | null => (s.phase === "active" ? currentStep(s)?.target ?? null : null);

const applies = (step: StepDef | undefined, status: string) => !step || !step.statuses || step.statuses.includes(status);
const fresh = (procedure: ProcedureDef): StepOutcome[] => procedure.steps.map(() => "pending" as const);

/** Starts a procedure for a document. Returns undefined when it has no step or the first step does not apply in this status (nothing to guide). */
export function start(procedure: ProcedureDef, doc: DocumentRef, snap: Snapshot): State | undefined {
  if (procedure.steps.length === 0 || !applies(procedure.steps[0], snap.status) || !snap.targetPresent) return undefined;
  return { phase: "active", procedure, doc: { companyId: doc.companyId, documentId: doc.documentId }, status: snap.status, revision: snap.revision, cursor: 0,
    outcomes: fresh(procedure), seen: [], rejection: undefined, blocked: undefined, endReason: undefined };
}

function advance(s: State, outcome: "verified" | "skipped", extra: Partial<State> = {}): State {
  const outcomes = s.outcomes.map((o, i) => (i === s.cursor ? outcome : o));
  const cursor = s.cursor + 1;
  if (cursor >= s.procedure.steps.length) {
    // Completed-with-skips is a DISTINCT outcome: a skipped step is never reported as verified, even if every other step was.
    return { ...s, ...extra, outcomes, cursor, phase: outcomes.includes("skipped") ? "completedWithSkips" : "completed", rejection: undefined };
  }
  if (!applies(s.procedure.steps[cursor], extra.status ?? s.status)) return { ...s, ...extra, outcomes, cursor, phase: "ended", endReason: "status_not_applicable", rejection: undefined };
  return { ...s, ...extra, outcomes, cursor, rejection: undefined };
}

function onEvent(s: State, e: Readonly<AssistantEvent>): State {
  // Only an ACTIVE procedure reacts: while paused, finished or dismissed every event is inert (hidden activity never completes a step).
  if (s.phase !== "active") return s;
  if (e.companyId !== s.doc.companyId || e.documentId !== s.doc.documentId) return s;            // wrong document
  const key = e.requestId === undefined ? undefined : `${e.type}|${e.requestId}`;
  if (key !== undefined && s.seen.includes(key)) return s;                                        // duplicate (same kind, same request)
  // Revision rule: an event WITH a revision older than the known one is stale and ignored; newer ones are accepted and raise the known revision. An event WITHOUT a revision is not
  // stale-checked (it makes no revision claim) and leaves the known revision unchanged; the other guards (document, request id, status, kind) still apply.
  if (e.revision !== undefined && s.revision !== undefined && e.revision < s.revision) return s;  // stale / delayed
  const seen = key === undefined ? s.seen : [...s.seen, key].slice(-SEEN_LIMIT);
  const rev = e.revision !== undefined ? e.revision : s.revision;
  const step = s.procedure.steps[s.cursor] as StepDef;

  if (e.type === "revisionConflict") return { ...s, phase: "ended", endReason: "revision_conflict", seen, revision: rev, rejection: undefined };
  if (e.type === "contextChanged") {
    const status = e.status ?? s.status;
    if (!applies(step, status)) return { ...s, phase: "ended", endReason: "status_not_applicable", status, revision: rev, seen };
    return status === s.status && rev === s.revision ? s : { ...s, status, revision: rev, seen };
  }
  if (e.type === "validationRejected") {
    // Rejection leaves the step in place and keeps the recovery code for display; it is never progress.
    const mine = e.target === undefined || e.target === step.target || e.target === step.accepts.target;
    return mine ? { ...s, seen, rejection: { target: e.target, code: e.code } } : s;
  }
  if (e.type !== step.accepts.type || (step.accepts.target !== undefined && e.target !== step.accepts.target)) return s;   // unrelated action: index unchanged
  const status = e.status ?? s.status;
  if (!applies(step, status)) return s;                                // a conflicting document state never verifies the step
  if (step.requiresRequestId && e.requestId === undefined) return s;
  if (step.verify && !step.verify(e)) return s;
  return advance({ ...s, seen }, "verified", { status, revision: rev });
}

/** The reducer. Every transition that does not apply returns the SAME state object (idempotent and cheap to detect). */
export function reduce(s: State, a: Action): State {
  switch (a.type) {
    case "event": return onEvent(s, a.event);
    case "pause": return s.phase === "active" ? { ...s, phase: "paused", rejection: undefined } : s;
    case "resume": {
      if (s.phase !== "paused") return s;
      // Revalidate before continuing: the document may have changed (or closed) while paused.
      if (a.snapshot.closed) return { ...s, phase: "ended", endReason: "document_closed" };
      if (!applies(s.procedure.steps[s.cursor], a.snapshot.status)) return { ...s, phase: "ended", endReason: "status_not_applicable", status: a.snapshot.status };
      if (s.revision !== undefined && a.snapshot.revision !== undefined && a.snapshot.revision < s.revision) return s;
      if (!a.snapshot.targetPresent) return s.blocked === "target_missing" ? s : { ...s, blocked: "target_missing" };
      return { ...s, phase: "active", status: a.snapshot.status, revision: a.snapshot.revision ?? s.revision, blocked: undefined };
    }
    case "skip": return s.phase === "active" ? advance(s, "skipped") : s;
    case "restart": {
      // Resets ONLY the guidance cursor; never replays a business operation. A dismissed procedure is not restarted (dismissal ends it for this document).
      if (s.phase === "dismissed") return s;
      if (a.snapshot.closed) return { ...s, phase: "ended", endReason: "document_closed", rejection: undefined, blocked: undefined };
      if (!applies(s.procedure.steps[0], a.snapshot.status)) return { ...s, phase: "ended", endReason: "status_not_applicable", status: a.snapshot.status };
      // The first target must be on the screen: otherwise the procedure ends (it never restarts pointing at nothing).
      if (!a.snapshot.targetPresent) return { ...s, phase: "ended", endReason: "target_missing", status: a.snapshot.status, rejection: undefined, blocked: undefined };
      return { ...s, phase: "active", status: a.snapshot.status, revision: a.snapshot.revision, cursor: 0, outcomes: fresh(s.procedure), seen: [], rejection: undefined, blocked: undefined, endReason: undefined };
    }
    // A finished outcome (completed, completedWithSkips, ended) is never overwritten by a later dismiss.
    case "dismiss": return s.phase !== "active" && s.phase !== "paused" ? s : { ...s, phase: "dismissed", rejection: undefined, blocked: undefined };
    case "end": return s.phase === "completed" || s.phase === "completedWithSkips" || s.phase === "dismissed" || s.phase === "ended" ? s : { ...s, phase: "ended", endReason: a.reason, rejection: undefined };
  }
}

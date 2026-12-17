import type { DraftRecord, DraftSyncState } from "./types";

/**
 * Pure sync state machine (PHASE-4.7 S4). No I/O, no clock: callers pass `now`. There is deliberately NO approve, post or number event:
 * offline drafts only ever become server drafts through the online create/update (D-214, SRS 19 rule 5).
 */

/** Result of the online create/update (or validate dry run) for one draft. Codes follow docs/api-contracts/offline-drafts.md. */
export type SyncOutcome =
  | { readonly kind: "accepted" }
  | { readonly kind: "replayed" } // same idempotency key, same payload: the server returned the original (draft_key_exists / Replayed)
  | { readonly kind: "conflict"; readonly currentRevision: number | null } // draft_conflict / revision_conflict: server version wins
  | { readonly kind: "needs_review"; readonly code: string } // draft_needs_review, draft_sources_unsupported, field-level refusals
  | { readonly kind: "key_reused" } // idempotency_key_reused: the key already names a document with another payload; resolve with forkAsNew or discard
  | { readonly kind: "license_read_only" } // draft_license_read_only
  | { readonly kind: "failed"; readonly code: string | null }; // network or transient error, forbidden, unknown

export type DraftEvent =
  | { readonly type: "start"; readonly now: number }
  | { readonly type: "result"; readonly outcome: SyncOutcome; readonly now: number }
  | { readonly type: "edit"; readonly input: unknown; readonly now: number } // user edit or fix: back to pending, counters reset
  | { readonly type: "interrupted"; readonly now: number }
  // conflict resolution (no automatic merge): the user reviewed the server version, keep the offline input on top of it
  | { readonly type: "rebase"; readonly now: number }; // app restart or connection lost while syncing

export class InvalidTransitionError extends Error {
  constructor(readonly from: DraftSyncState, readonly event: string) {
    super(`draft_transition_invalid:${from}:${event}`);
  }
}

/** Maximum automatic retries of a transient failure before the draft waits for the user (no endless loops). */
export const MAX_AUTOMATIC_ATTEMPTS = 5;

export function newDraft(init: { id: string; docType: string; input: unknown; now: number; documentId?: string | null; baseRevision?: number | null }): DraftRecord {
  const documentId = init.documentId ?? null;
  const baseRevision = init.baseRevision ?? null;
  if ((documentId === null) !== (baseRevision === null)) throw new Error("draft_base_invalid");
  return { id: init.id, docType: init.docType, input: init.input, documentId, baseRevision, state: "pending", createdAt: init.now, updatedAt: init.now, attempts: 0, lastCode: null, currentRevision: null, approvalBlocked: false, maybeDelivered: false };
}

export function transition(draft: DraftRecord, event: DraftEvent): DraftRecord {
  const at = { updatedAt: event.now };
  switch (event.type) {
    case "start":
      if (draft.state !== "pending") throw new InvalidTransitionError(draft.state, "start");
      return { ...draft, ...at, state: "syncing", maybeDelivered: true };
    case "interrupted":
      // a syncing draft is replayable: the idempotency key makes the repeat safe; other states are untouched
      return draft.state === "syncing" ? { ...draft, ...at, state: "pending" } : draft;
    case "edit":
      // only pending, conflict and needs_review drafts are editable; syncing must settle first, done is final
      if (draft.state === "syncing" || draft.state === "done") throw new InvalidTransitionError(draft.state, "edit");
      // a possibly delivered payload is immutable under its idempotency key (see DraftRecord.maybeDelivered)
      if (draft.maybeDelivered) throw new InvalidTransitionError(draft.state, "edit_maybe_delivered");
      return { ...draft, ...at, input: event.input, state: "pending", attempts: 0, lastCode: null, currentRevision: null };
    case "rebase":
      // only a conflict that reported the server revision can be rebased onto it; otherwise fork or discard
      if (draft.state !== "conflict" || draft.currentRevision === null || draft.documentId === null) throw new InvalidTransitionError(draft.state, "rebase");
      return { ...draft, ...at, state: "pending", baseRevision: draft.currentRevision, currentRevision: null, attempts: 0, lastCode: null, maybeDelivered: false };
    case "result": {
      if (draft.state !== "syncing") throw new InvalidTransitionError(draft.state, "result");
      const o = event.outcome;
      switch (o.kind) {
        case "accepted":
        case "replayed":
          return { ...draft, ...at, state: "done", lastCode: null, maybeDelivered: false };
        case "conflict":
          // no automatic merge: the server version wins and the offline copy is kept for the user
          return { ...draft, ...at, state: "conflict", lastCode: "draft_conflict", currentRevision: o.currentRevision, maybeDelivered: false };
        case "needs_review":
          return { ...draft, ...at, state: "needs_review", lastCode: o.code, maybeDelivered: false };
        case "key_reused":
          // the server holds another payload under this id: never auto-retry, payload stays immutable (maybeDelivered stays true)
          return { ...draft, ...at, state: "needs_review", lastCode: "idempotency_key_reused", maybeDelivered: true };
        case "license_read_only":
          // D-577: licence read-only accepts no new draft or edit. The draft is preserved: stay pending, flagged, no retry loop; reconnect/resume lets the server decide again.
          return { ...draft, ...at, state: "pending", lastCode: "draft_license_read_only", approvalBlocked: true, attempts: MAX_AUTOMATIC_ATTEMPTS, maybeDelivered: false };
        case "failed":
          return { ...draft, ...at, state: "pending", lastCode: o.code, attempts: draft.attempts + 1 };
      }
    }
  }
}

/**
 * Continue from a copy under a NEW id (new idempotency key): the way to change a possibly delivered draft or to keep the offline input after
 * a conflict that cannot be rebased. Not allowed while syncing or done. The caller stores the copy and then deletes or keeps the original.
 */
export function forkAsNew(draft: DraftRecord, newId: string, now: number): DraftRecord {
  if (draft.state === "syncing" || draft.state === "done") throw new InvalidTransitionError(draft.state, "fork");
  if (newId === draft.id) throw new Error("draft_fork_same_id");
  return newDraft({ id: newId, docType: draft.docType, input: draft.input, now });
}

/** A draft may be discarded by the user in every state except syncing (a request is in flight) and done (nothing left to discard). */
export function isDiscardable(draft: DraftRecord): boolean {
  return draft.state !== "syncing" && draft.state !== "done";
}

/** A draft the queue may send now (pending, not parked after repeated failure or read-only). */
export function isSendable(draft: DraftRecord): boolean {
  return draft.state === "pending" && draft.attempts < MAX_AUTOMATIC_ATTEMPTS;
}

/** Reconnect: failed and parked drafts get a fresh attempt budget; read-only flag is cleared so the server decides again. Settled states are untouched. */
export function onReconnect(draft: DraftRecord, now: number): DraftRecord {
  if (draft.state === "syncing") return transition(draft, { type: "interrupted", now });
  if (draft.state !== "pending") return draft;
  return { ...draft, updatedAt: now, attempts: 0, approvalBlocked: false };
}

/** Send order: oldest first, id as tie-break (deterministic replay). */
export function nextToSync(drafts: readonly DraftRecord[]): DraftRecord | null {
  const sendable = drafts.filter(isSendable).sort((a, b) => a.createdAt - b.createdAt || (a.id < b.id ? -1 : a.id > b.id ? 1 : 0));
  return sendable[0] ?? null;
}

/** Visible pending count (PHASE-4.7 retention): everything not done is still the user's data. */
export function pendingCount(drafts: readonly DraftRecord[]): number {
  return drafts.filter((d) => d.state !== "done").length;
}

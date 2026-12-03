/**
 * The typed assistance event bus (UI slice 7a-1, D-370). TINY and dependency-free on purpose: it is the only part of the assistant a business screen may import (to PUBLISH), so it
 * must stay in the shell chunk and cost nothing when assistance is off.
 *
 * Contract (owner mandate, ASSISTANT-CONTRACT items 3 and 5):
 * - Every event is DOCUMENT-SCOPED: it carries company, document, status, revision and request identity. The bus only routes by company + document; the reducer judges the rest.
 * - Events are DETERMINISTIC facts published by the screen's own controller AFTER its own validation / confirmed result. Text, labels, clicks and the absence of an error are never events.
 * - `publish` takes a FACTORY: with no subscriber the factory is never called, so nothing is constructed for disabled assistance.
 * - A throwing subscriber never breaks the publisher or other subscribers; delivery is synchronous and re-entrant publishes are queued, so order is the publish order.
 * - Read-only by construction: a subscriber receives a frozen copy; nothing it does can change the publishing form.
 */

/** Closed list of event kinds. Adding a kind is a typed change, so a producer cannot invent a kind a procedure does not know. */
export const ASSISTANT_EVENT_TYPES = [
  "fieldCommitted", "validationRejected", "recordOpened", "draftSaveSucceeded", "submitSucceeded", "postConfirmed", "reportCompleted", "recordInspected", "contextChanged", "revisionConflict",
] as const;
export type AssistantEventType = (typeof ASSISTANT_EVENT_TYPES)[number];

/** Identity of the document an event belongs to. `documentId` is an opaque record id or the unsaved-draft instance id (never document text). */
export interface DocumentRef { readonly companyId: string; readonly documentId: string }

export interface AssistantEvent extends DocumentRef {
  readonly type: AssistantEventType;
  /** Stable registered target id (for example `journal.date`), never a label. */
  readonly target?: string;
  /** Domain outcome or error code (for example `code_taken`), never a translated message. */
  readonly code?: string;
  /** Document status as the screen knows it right now (for example `draft`). */
  readonly status?: string;
  /** Document revision after the event (integer, increases with every confirmed server save). */
  readonly revision?: number;
  /** Identity of the request the outcome answers; a repeated id is a duplicate. */
  readonly requestId?: string;
}

export type Unsubscribe = () => void;
export type EventHandler = (event: Readonly<AssistantEvent>) => void;

export interface EventBus {
  /** Delivers to `handler` every event of this document (company + document id match); events of any other document are never handed over. */
  subscribe(doc: DocumentRef, handler: EventHandler, onDropped?: () => void): Unsubscribe;
  /** `build` runs only when somebody listens (to `scope`'s document when given). */
  publish(build: () => AssistantEvent, scope?: DocumentRef): void;
  readonly active: boolean;
  readonly subscriberCount: number;
  /** Drops every subscriber (sign-out, company switch) and tells each one (`onDropped`), so none is left silently deaf. */
  clear(): void;
}

/** Own deep copy (events are plain data) so nothing a subscriber holds aliases the publisher's objects, and a deep freeze so nothing nested can be changed. */
function structuredCopy<T>(v: T): T {
  if (v === null || typeof v !== "object") return v;
  if (Array.isArray(v)) return v.map(structuredCopy) as unknown as T;
  const out: Record<string, unknown> = {};
  for (const k in v as Record<string, unknown>) if (Object.hasOwn(v as object, k)) out[k] = structuredCopy((v as Record<string, unknown>)[k]);
  return out as T;
}
function deepFreeze<T>(v: T): Readonly<T> {
  if (v !== null && typeof v === "object") { for (const k in v as Record<string, unknown>) deepFreeze((v as Record<string, unknown>)[k]); Object.freeze(v); }
  return v;
}

export function createEventBus(): EventBus {
  const subs = new Set<{ doc: DocumentRef; handler: EventHandler; onDropped?: () => void }>();
  const queue: Readonly<AssistantEvent>[] = [];
  let draining = false;
  const same = (a: DocumentRef, b: DocumentRef) => a.companyId === b.companyId && a.documentId === b.documentId;

  function drain(): void {
    if (draining) return;
    draining = true;
    try {
      while (queue.length) {
        const e = queue.shift() as Readonly<AssistantEvent>;
        for (const s of [...subs]) {
          if (!subs.has(s) || !same(s.doc, e)) continue;
          try { s.handler(e); } catch { /* a faulty subscriber never reaches the publisher or its neighbours */ }
        }
      }
    } finally { draining = false; }
  }

  return {
    subscribe(doc, handler, onDropped) {
      const entry = { doc: { companyId: doc.companyId, documentId: doc.documentId }, handler, onDropped };
      subs.add(entry);
      return () => { subs.delete(entry); };
    },
    publish(build, scope) {
      if (subs.size === 0) return;
      if (scope) { let any = false; for (const s of subs) if (same(s.doc, scope)) { any = true; break; } if (!any) return; }
      let e: AssistantEvent;
      try { e = build(); } catch { return; }
      queue.push(deepFreeze(structuredCopy(e)));
      drain();
    },
    get active() { return subs.size > 0; },
    get subscriberCount() { return subs.size; },
    clear() {
      const dropped = [...subs];
      subs.clear(); queue.length = 0;
      for (const s of dropped) { try { s.onDropped?.(); } catch { /* isolated */ } }
    },
  };
}

/** The application-wide bus. Screens call `assistantBus.publish(() => ({...}), ref)` (slice 7b); the lazy engine subscribes only while guided assistance is on. */
export const assistantBus: EventBus = createEventBus();

/**
 * The adapter a screen implements so the engine can read its state and mark a target. READ-ONLY projections and a visual highlight; it has NO method that saves, submits, posts or edits.
 * (Interface only in slice 7a-1: the journal controller implements it in slice 7b.)
 */
export interface AssistantAdapter {
  readonly doc: DocumentRef;
  /** Current projection, or undefined when the document is no longer open. */
  snapshot(): { status: string; revision?: number; targetPresent(targetId: string): boolean } | undefined;
  /** Marks (or with null clears) the highlighted target. Visual only: never alters a value, focus or scroll. */
  highlight(targetId: string | null): void;
}

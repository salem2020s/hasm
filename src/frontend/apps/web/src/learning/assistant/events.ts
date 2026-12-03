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
  /** `listener` runs on every `clear()` BEFORE the subscribers are dropped, even when nobody is subscribed: a PAUSED session (detached from the bus) learns that guidance was reset and releases itself. */
  onClear(listener: () => void): Unsubscribe;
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
  const clearListeners = new Set<() => void>();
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
    onClear(listener) { clearListeners.add(listener); return () => { clearListeners.delete(listener); }; },
    clear() {
      for (const l of [...clearListeners]) { try { l(); } catch { /* isolated */ } }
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

/**
 * The open-document registry (UI slice 7b, D-371). A screen that offers a guided procedure REGISTERS its open document here (identity plus a READ-ONLY projection getter) so the lazily loaded host
 * can find the document without importing the screen. It is a few lines and an array: with nobody watching it costs one closure per open document. The projection getter reads the screen's own
 * refs; it has no method that edits, saves or submits (the host reads `status`, `revision` and whether the user may edit).
 */
export interface DocumentProjection {
  /** Document status as the screen knows it (for example `draft`; an unsaved new document is `draft`). */
  readonly status: string;
  readonly revision?: number;
  /** True when the signed-in user may edit this document right now (the screen's own server-derived decision; the server still authorizes every command). */
  readonly editable: boolean;
}
/**
 * Where a guided target lives inside an editor that owns tabs (Revision 4, slice R4-4). Declared by the EDITOR beside its own tab ids, so the host never imports a screen. `tab` is the owning tab id,
 * `disclosure` an optional path of collapsed sections to open (outermost first). `permitted` (the screen's own server-derived decision) and `available` (the control exists for this record, for example
 * bank-kind only) are read-only predicates; the host answers an explicit Locate with a localized explanation instead of focusing when one of them is false.
 */
export interface LocateRoute {
  readonly tab: string;
  readonly disclosure?: readonly string[];
  readonly permitted?: () => boolean;
  readonly available?: () => boolean;
}
/** The editor's reveal contract: make the tab (and the disclosures) visible SYNCHRONOUSLY, so the panel is no longer hidden/inert when the host focuses. It only changes what is visible: never the draft, a value, a revision or a save. */
export interface LocateSupport {
  readonly routes: Readonly<Record<string, LocateRoute>>;
  reveal(tab: string, disclosure: readonly string[]): void;
}
export interface OpenDocument {
  readonly doc: DocumentRef;
  /** Optional: the owning tab of each guided target of this editor (absent for a screen without tabs). */
  readonly locate?: LocateSupport;
  /** Stable page id the document belongs to (for example `accounting.journal`). */
  readonly pageId: string;
  projection(): DocumentProjection;
}
export interface DocumentRegistry {
  register(d: OpenDocument): Unsubscribe;
  /** The most recently registered document that is still open, or undefined. */
  current(): OpenDocument | undefined;
  /** Notified (without data) whenever a document is registered or closed. */
  watch(listener: () => void): Unsubscribe;
  clear(): void;
}
export function createDocumentRegistry(): DocumentRegistry {
  const open: OpenDocument[] = [];
  const listeners = new Set<() => void>();
  const notify = () => { for (const l of [...listeners]) { try { l(); } catch { /* isolated */ } } };
  return {
    register(d) {
      const entry: OpenDocument = { doc: { companyId: d.doc.companyId, documentId: d.doc.documentId }, pageId: d.pageId, projection: d.projection, locate: d.locate };
      open.push(entry); notify();
      return () => { const i = open.indexOf(entry); if (i >= 0) { open.splice(i, 1); notify(); } };
    },
    current: () => open[open.length - 1],
    watch(l) { listeners.add(l); return () => { listeners.delete(l); }; },
    clear() { open.length = 0; notify(); },
  };
}
/** The application-wide registry of open documents that offer guidance. */
export const assistantDocuments: DocumentRegistry = createDocumentRegistry();

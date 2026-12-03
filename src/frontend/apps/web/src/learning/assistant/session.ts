import type { AssistantAdapter, EventBus, Unsubscribe } from "./events";
import { reduce, start, targetOf, type EndReason, type ProcedureDef, type Snapshot, type State } from "./procedure";

/**
 * The guidance session (UI slice 7a-1, D-370): binds ONE procedure to ONE document through an adapter and the event bus, and owns every resource the assistant holds
 * (the bus subscription, the pending highlight callback, the highlight itself). Active = subscribed + highlighted; paused / finished / disposed = detached, no callback pending, no highlight.
 * It imports nothing that can mutate business data: it reads the adapter's projection and writes only the adapter's visual highlight.
 */
export interface SessionOptions {
  bus: EventBus;
  adapter: AssistantAdapter;
  /** Reads the CURRENT value of the learningGuided choice. A session that finds it off refuses to start and tears itself down. */
  enabled(): boolean;
  /** Called after every state change (a React host re-renders from it). */
  onChange?(state: State | undefined): void;
  /** Documents the user dismissed in this session (shared by sessions of one host): a dismissed document is never started again. */
  dismissed?: Set<string>;
}

export interface Session {
  readonly state: State | undefined;
  start(procedure: ProcedureDef): State | undefined;
  pause(): void;
  resume(): void;
  skip(): void;
  restart(): void;
  dismiss(): void;
  /** Sign-out, company switch, document close, preference off: ends the procedure, detaches everything. Idempotent. */
  teardown(reason: EndReason): void;
  /** The company the signed-in user works in changed: a session of another company ends. */
  scopeChanged(companyId: string): void;
  /** Number of resources currently held (subscription + pending callback + highlight): 0 once detached. For tests and leak checks. */
  readonly held: number;
}

export const docKey = (d: { companyId: string; documentId: string }) => `${d.companyId}\u0000${d.documentId}`;

export function createSession(o: SessionOptions): Session {
  let state: State | undefined;
  let unsub: Unsubscribe | undefined;
  let timer: ReturnType<typeof setTimeout> | undefined;
  let highlighted: string | null = null;
  let disposed = false;
  const dismissed = o.dismissed ?? new Set<string>();

  const snapshot = (): Snapshot => {
    const s = o.adapter.snapshot();
    // A document that is no longer open has no applicable status: the engine ends the procedure.
    if (!s) return { status: "", targetPresent: false, closed: true };
    const step = state?.procedure.steps[state.cursor];
    return { status: s.status, revision: s.revision, targetPresent: step ? s.targetPresent(step.target) : true };
  };
  const setHighlight = (t: string | null) => { if (t !== highlighted) { highlighted = t; try { o.adapter.highlight(t); } catch { /* visual only */ } } };
  const detach = () => { unsub?.(); unsub = undefined; if (timer !== undefined) { clearTimeout(timer); timer = undefined; } setHighlight(null); };
  // If the bus is cleared from outside (`assistantBus.clear()`), this session is told and ends: a live session is never left deaf.
  const attach = () => { if (!unsub) unsub = o.bus.subscribe(o.adapter.doc, (event) => apply({ type: "event", event }), () => { unsub = undefined; teardown("scope_changed"); }); };

  function sync(): void {
    const t = state ? targetOf(state) : null;
    if (state?.phase === "active") {
      attach();
      // The highlight is applied from a cancellable callback, never inline in the publisher's call stack.
      if (timer !== undefined) clearTimeout(timer);
      timer = setTimeout(() => { timer = undefined; if (state?.phase === "active") setHighlight(t); }, 0);
    } else detach();
    o.onChange?.(state);
  }
  function apply(a: Parameters<typeof reduce>[1]): void {
    if (!state || disposed) return;
    // Assistance switched off mid-flight: nothing more is processed.
    if (!o.enabled()) { teardown("assistance_disabled"); return; }
    let next = reduce(state, a);
    if (next.phase === "active" && a.type === "event" && next !== state && o.adapter.snapshot() === undefined) next = reduce(next, { type: "end", reason: "document_closed" });
    if (next === state) return;
    state = next;
    if (state.phase === "dismissed") dismissed.add(docKey(state.doc));
    sync();
  }
  function teardown(reason: EndReason): void {
    if (disposed) return;
    disposed = true;
    if (state) state = reduce(state, { type: "end", reason });
    detach();
    o.onChange?.(state);
  }

  return {
    get state() { return state; },
    get held() { return (unsub ? 1 : 0) + (timer !== undefined ? 1 : 0) + (highlighted !== null ? 1 : 0); },
    start(procedure) {
      if (disposed || !o.enabled() || dismissed.has(docKey(o.adapter.doc))) return undefined;
      const s = o.adapter.snapshot();
      if (!s) return undefined;
      const first = procedure.steps[0];
      const created = start(procedure, o.adapter.doc, { status: s.status, revision: s.revision, targetPresent: first ? s.targetPresent(first.target) : false });
      if (!created) return undefined;
      state = created;
      sync();
      return state;
    },
    pause() { apply({ type: "pause" }); },
    resume() { apply({ type: "resume", snapshot: snapshot() }); },
    skip() { apply({ type: "skip" }); },
    restart() {
      if (!state || disposed) return;
      const s = o.adapter.snapshot();
      const first = state.procedure.steps[0];
      apply({ type: "restart", snapshot: s ? { status: s.status, revision: s.revision, targetPresent: first ? s.targetPresent(first.target) : false } : { status: "", targetPresent: false, closed: true } });
    },
    dismiss() { apply({ type: "dismiss" }); },
    teardown,
    scopeChanged(companyId) { if (state && companyId !== state.doc.companyId) teardown("scope_changed"); },
  };
}

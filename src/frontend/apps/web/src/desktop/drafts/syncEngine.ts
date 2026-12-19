import { defaultTimers, type TimerPort } from "./reconnect";
import type { AuthRequired, DraftTransport, PutResult } from "./draftTransport";
import { forkAsNew, MAX_AUTOMATIC_ATTEMPTS, nextToSync, newDraft, onReconnect, transition, isDiscardable, isSendable, type SyncOutcome } from "./syncMachine";
import { type DraftRecord, type DraftScope, type DraftStore, isValidScope } from "./types";

/**
 * Offline-draft sync engine (Phase 4.7 S4). Drains the DraftStore queue against the server through a DraftTransport, using ONLY the pure state
 * machine (`syncMachine`) for every state change. It never approves, posts or numbers anything (D-214): a draft becomes a server draft through the
 * online create/update, nothing more.
 *
 * Guarantees (each covered by syncEngine.test.ts):
 *  - one drain at a time (single flight); a second trigger while draining only requests one more pass,
 *  - a draft is persisted as `syncing` BEFORE its request; the id is the idempotency key, so a crash, a lost response or a repeat after reconnect
 *    resends the same key and the server replays (never a second document),
 *  - failures back off exponentially (bounded) in memory; after MAX_AUTOMATIC_ATTEMPTS a draft is PARKED (not sendable) and is never retried
 *    automatically: only a reconnect, `resume` or a user edit gives it a new budget,
 *  - a reconnect never touches the draft in flight; it is applied between passes,
 *  - session problems (401, company not selected) stop the queue without consuming attempts,
 *  - switching the user aborts the request and waits for the pass to settle; other scopes are kept unless the caller asks to delete them (Q2).
 */

export interface BackoffPolicy {
  /** Delay after the first failure. Default 2000 ms. */
  readonly baseMs?: number;
  /** Upper bound of one delay. Default 60000 ms. */
  readonly maxMs?: number;
  /** Applied to the capped delay (for example equal jitter). Default: identity. Injected so tests are deterministic. */
  readonly jitter?: (ms: number) => number;
}

export interface SyncEngineOptions {
  readonly store: DraftStore;
  readonly transport: DraftTransport;
  readonly scope: DraftScope | null;
  readonly clock?: () => number;
  readonly timers?: TimerPort;
  readonly backoff?: BackoffPolicy;
  /** Dry-run `validate` before every real put (default true). A refusal of the dry run is applied without sending the put. */
  readonly validateFirst?: boolean;
  /** Called after a draft changed (null: many/unknown). Must not throw (a throw is swallowed). */
  readonly onChange?: (id: string | null) => void;
  readonly onAuthRequired?: (code: AuthRequired["code"]) => void;
  readonly onError?: (error: unknown) => void;
}

export interface NewDraftInput {
  readonly id: string;
  readonly docType: string;
  readonly input: unknown;
  readonly documentId?: string | null;
  readonly baseRevision?: number | null;
}

export interface EditOptions {
  /** Conflict that reported the server revision: rebase onto it first (keeps documentId/baseRevision), then apply the edit. */
  readonly rebaseFirst?: boolean;
  /** Conflict: knowingly drop the server revision (a later rebase is then impossible: only fork or discard). */
  readonly forgetServerRevision?: boolean;
}

export interface ForkResult {
  readonly draft: DraftRecord;
  /** True when the original edited a server draft: the copy is a NEW draft (create), the link to the server document is dropped (Q-C14 L-4). */
  readonly serverBaseDropped: boolean;
}

export interface SyncEngine {
  /** Recovers drafts left `syncing` by a crash (replayable by key) and starts a pass. */
  start(): Promise<void>;
  enqueue(input: NewDraftInput): Promise<DraftRecord>;
  edit(id: string, input: unknown, opts?: EditOptions): Promise<DraftRecord>;
  rebase(id: string): Promise<DraftRecord>;
  fork(id: string, newId: string): Promise<ForkResult>;
  discard(id: string): Promise<void>;
  /** Gives one parked or read-only-flagged draft a fresh attempt budget and starts a pass. */
  resume(id: string): Promise<void>;
  /** Connection (re)established or session restored: fresh budgets for pending drafts, stuck `syncing` recovered, then a pass. */
  notifyReconnect(): void;
  /** Single-flight pass over the queue; resolves when no more work is due now. */
  drain(): Promise<void>;
  /**
   * User or company switch: abort, settle, then bind the engine to the new scope. Unsent drafts of every other scope are KEPT (decided Q2, SRS 19 rule 6: no loss of drafts);
   * they stay encrypted in the store under their own user and company and are visible only to an engine bound to that exact scope. Only an explicit `{ wipeOthers: true }`
   * (the user chose to delete) removes every other scope.
   */
  switchScope(next: DraftScope, opts?: ScopeLeaveOptions): Promise<void>;
  /**
   * Logout: abort, settle, no scope afterwards. The active scope's unsent drafts are KEPT by default (decided Q2); only an explicit `{ wipe: true }` (the user chose to delete) removes them.
   */
  logout(opts?: LogoutOptions): Promise<void>;
  /** Stops everything (timers, requests). The engine is unusable afterwards. */
  dispose(): Promise<void>;
}

export interface ScopeLeaveOptions { /** Delete every other scope's drafts. Default false: drafts are kept. */ wipeOthers?: boolean }
export interface LogoutOptions { /** Delete the active scope's drafts. Default false: drafts are kept. */ wipe?: boolean }

export function createSyncEngine(opts: SyncEngineOptions): SyncEngine {
  const { store, transport } = opts;
  const clock = opts.clock ?? (() => Date.now());
  const timers = opts.timers ?? defaultTimers;
  const baseMs = opts.backoff?.baseMs ?? 2000;
  const maxMs = opts.backoff?.maxMs ?? 60000;
  const jitter = opts.backoff?.jitter ?? ((ms: number) => ms);
  const validateFirst = opts.validateFirst ?? true;

  let scope: DraftScope | null = opts.scope && isValidScope(opts.scope) ? opts.scope : null;
  let disposed = false;
  let running: Promise<void> | null = null;
  let rerun = false;
  let reconnectPending = false;
  let authBlocked = false;
  let switching: Promise<void> | null = null;
  let controller: AbortController | null = null;
  let wake: unknown = null;
  const notBefore = new Map<string, number>();

  // serialises every read-modify-write of one record against the others (the network await is NEVER inside it)
  let tail: Promise<unknown> = Promise.resolve();
  const exclusive = <T>(fn: () => Promise<T>): Promise<T> => {
    const run = tail.then(fn, fn);
    tail = run.catch(() => undefined);
    return run;
  };

  const emit = (id: string | null) => { try { opts.onChange?.(id); } catch { /* listener errors never break the queue */ } };
  const fail = (e: unknown) => { try { opts.onError?.(e); } catch { /* ignore */ } };
  const clearWake = () => { if (wake !== null) timers.clearTimeout(wake); wake = null; };
  const needScope = (): DraftScope => {
    if (!scope) throw new Error("draft_engine_no_scope");
    return scope;
  };
  const ready = async () => { if (switching) await switching; if (disposed) throw new Error("draft_engine_disposed"); };

  const delayFor = (attempts: number) => Math.max(0, jitter(Math.min(maxMs, baseMs * 2 ** Math.max(0, attempts - 1))));

  /** Read the CURRENT record, let `fn` compute the next one (null = no change), persist. Returns the stored record or null. */
  function apply(sc: DraftScope, id: string, fn: (cur: DraftRecord) => DraftRecord | null): Promise<DraftRecord | null> {
    return exclusive(async () => {
      const cur = await store.get(sc, id);
      if (!cur) return null;
      const next = fn(cur);
      if (!next) return null;
      await store.put(sc, next);
      emit(id);
      return next;
    });
  }

  async function armWake(sc: DraftScope): Promise<void> {
    clearWake();
    if (disposed || authBlocked || scope !== sc) return;
    const list = await store.list(sc);
    const now = clock();
    let soonest: number | null = null;
    for (const d of list) {
      if (!isSendable(d)) continue;
      const nb = notBefore.get(d.id);
      if (nb !== undefined && nb > now && (soonest === null || nb < soonest)) soonest = nb;
    }
    if (soonest === null || scope !== sc) return;
    wake = timers.setTimeout(() => { wake = null; void drain(); }, Math.max(0, soonest - now));
  }

  async function applyReconnect(sc: DraftScope): Promise<void> {
    notBefore.clear();
    const list = await store.list(sc);
    for (const d of list) {
      await apply(sc, d.id, (cur) => {
        const next = onReconnect(cur, clock());
        return next.state !== cur.state || next.attempts !== cur.attempts || next.approvalBlocked !== cur.approvalBlocked ? next : null;
      });
    }
  }

  async function finish(sc: DraftScope, id: string, outcome: SyncOutcome): Promise<void> {
    const stored = await apply(sc, id, (cur) => (cur.state === "syncing" ? transition(cur, { type: "result", outcome, now: clock() }) : null));
    if (stored && stored.state === "pending" && stored.attempts > 0 && stored.attempts < MAX_AUTOMATIC_ATTEMPTS) notBefore.set(id, clock() + delayFor(stored.attempts));
    else notBefore.delete(id);
  }

  /** Returns true when the pass must stop (network down, session problem, abort). */
  async function syncOne(sc: DraftScope, d: DraftRecord, signal: AbortSignal, eligible: ReadonlySet<string> | null): Promise<boolean> {
    const started = await apply(sc, d.id, (cur) => (isSendable(cur) ? transition(cur, { type: "start", now: clock() }) : null));
    if (!started) return false; // edited, discarded or parked meanwhile
    if (eligible && !eligible.has(started.docType)) {
      await finish(sc, d.id, { kind: "needs_review", code: "draft_type_not_eligible" });
      return false;
    }
    let result: PutResult;
    try {
      result = { kind: "failed", code: "client_error" };
      let proceed = true;
      if (validateFirst) {
        const v = await transport.validate(started, signal);
        if (v.kind === "auth_required") result = v, proceed = false;
        else if (v.kind === "stop") result = v.outcome, proceed = false;
      }
      if (proceed) result = await transport.put(started, signal);
    } catch (e) {
      if (signal.aborted) {
        await apply(sc, d.id, (cur) => transition(cur, { type: "interrupted", now: clock() }));
        return true;
      }
      result = e instanceof Error && e.message === "draft_input_invalid" ? { kind: "needs_review", code: "draft_input_invalid" } : { kind: "failed", code: "client_error" };
    }
    if (result.kind === "auth_required") {
      // not the draft's fault: back to pending without consuming an attempt, queue stops until reconnect/resume
      await apply(sc, d.id, (cur) => transition(cur, { type: "interrupted", now: clock() }));
      authBlocked = true;
      try { opts.onAuthRequired?.(result.code); } catch { /* ignore */ }
      return true;
    }
    await finish(sc, d.id, result);
    return result.kind === "failed" && result.code === "network";
  }

  async function pass(): Promise<void> {
    const sc = scope;
    if (!sc) return;
    const ctl = new AbortController();
    controller = ctl;
    try {
      if (reconnectPending) {
        reconnectPending = false;
        authBlocked = false;
        await applyReconnect(sc);
      }
      if (authBlocked) return;
      let eligible: ReadonlySet<string> | null = null;
      const el = await transport.eligibleTypes(ctl.signal).catch(() => null);
      if (el?.kind === "auth_required") {
        authBlocked = true;
        try { opts.onAuthRequired?.(el.code); } catch { /* ignore */ }
        return;
      }
      if (el?.kind === "ok") eligible = new Set(el.types.map((t) => t.docType)); // unavailable: no client-side filtering, the server dry run decides
      for (;;) {
        if (ctl.signal.aborted || disposed || scope !== sc) break;
        const list = await store.list(sc);
        const now = clock();
        const next = nextToSync(list.filter((d) => isSendable(d) && (notBefore.get(d.id) ?? 0) <= now));
        if (!next) break;
        if (await syncOne(sc, next, ctl.signal, eligible)) break;
      }
    } catch (e) {
      if (!ctl.signal.aborted) fail(e);
    } finally {
      if (controller === ctl) controller = null;
    }
    if (!ctl.signal.aborted) await armWake(sc).catch(fail);
  }

  function drain(): Promise<void> {
    if (disposed || switching || !scope) return Promise.resolve();
    if (running) {
      rerun = true;
      return running;
    }
    clearWake();
    running = (async () => {
      try {
        do {
          rerun = false;
          await pass();
        } while (rerun && !disposed && !switching);
      } finally {
        running = null;
      }
    })();
    return running;
  }

  async function settle(): Promise<void> {
    clearWake();
    controller?.abort();
    const r = running;
    if (r) await r.catch(() => undefined);
  }

  return {
    async start() {
      await ready();
      needScope();
      reconnectPending = true; // stuck `syncing` drafts become pending (replay by key); fresh budgets on a new session
      await drain();
    },
    async enqueue(input) {
      await ready();
      const sc = needScope();
      const draft = newDraft({ id: input.id, docType: input.docType, input: input.input, now: clock(), documentId: input.documentId, baseRevision: input.baseRevision });
      await exclusive(async () => {
        if (await store.get(sc, draft.id)) throw new Error("draft_id_exists"); // never overwrite a record (it may be maybeDelivered)
        await store.put(sc, draft);
      });
      emit(draft.id);
      void drain();
      return draft;
    },
    async edit(id, input, eo) {
      await ready();
      const sc = needScope();
      const out = await apply(sc, id, (cur) => {
        let base = cur;
        if (cur.state === "conflict" && cur.currentRevision !== null && cur.documentId !== null) {
          if (eo?.rebaseFirst) base = transition(cur, { type: "rebase", now: clock() });
          else if (!eo?.forgetServerRevision) throw new Error("draft_rebase_required"); // an edit would drop the server revision (Q-C14 L-5)
        }
        return transition(base, { type: "edit", input, now: clock() });
      });
      if (!out) throw new Error("draft_not_found");
      notBefore.delete(id);
      void drain();
      return out;
    },
    async rebase(id) {
      await ready();
      const sc = needScope();
      const out = await apply(sc, id, (cur) => transition(cur, { type: "rebase", now: clock() }));
      if (!out) throw new Error("draft_not_found");
      notBefore.delete(id);
      void drain();
      return out;
    },
    async fork(id, newId) {
      await ready();
      const sc = needScope();
      return exclusive(async () => {
        const cur = await store.get(sc, id);
        if (!cur) throw new Error("draft_not_found");
        if (await store.get(sc, newId)) throw new Error("draft_id_exists");
        const copy = forkAsNew(cur, newId, clock());
        await store.put(sc, copy);
        emit(newId);
        void drain();
        return { draft: copy, serverBaseDropped: cur.documentId !== null };
      });
    },
    async discard(id) {
      await ready();
      const sc = needScope();
      await exclusive(async () => {
        const cur = await store.get(sc, id);
        if (!cur) return;
        if (!isDiscardable(cur)) throw new Error("draft_not_discardable");
        await store.delete(sc, id);
        notBefore.delete(id);
        emit(id);
      });
    },
    async resume(id) {
      await ready();
      const sc = needScope();
      authBlocked = false;
      await apply(sc, id, (cur) => {
        const next = onReconnect(cur, clock());
        return next.state !== cur.state || next.attempts !== cur.attempts || next.approvalBlocked !== cur.approvalBlocked ? next : null;
      });
      notBefore.delete(id);
      await drain();
    },
    notifyReconnect() {
      if (disposed || !scope) return;
      reconnectPending = true;
      authBlocked = false;
      notBefore.clear();
      void drain();
    },
    drain,
    async switchScope(next, leave) {
      if (!isValidScope(next)) throw new Error("draft_scope_invalid");
      await ready();
      const op = (async () => {
        await settle();
        notBefore.clear();
        authBlocked = false;
        reconnectPending = false;
        scope = next;
        if (leave?.wipeOthers === true) await exclusive(() => store.wipeOthers(next));
      })();
      switching = op.finally(() => { switching = null; });
      await switching;
      emit(null);
    },
    async logout(leave) {
      if (disposed) return;
      const old = scope;
      const op = (async () => {
        await settle();
        notBefore.clear();
        authBlocked = false;
        reconnectPending = false;
        scope = null;
        if (old && leave?.wipe === true) await exclusive(() => store.wipe(old));
      })();
      switching = op.finally(() => { switching = null; });
      await switching;
      emit(null);
    },
    async dispose() {
      disposed = true;
      await settle();
    },
  };
}

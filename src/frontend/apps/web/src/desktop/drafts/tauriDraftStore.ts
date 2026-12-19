import { type DraftRecord, type DraftScope, type DraftStore, type DraftSyncState, isValidScope } from "./types";

/**
 * `DraftStore` over the native sealed store (src/desktop/src-tauri/src/{draft_store,draft_commands}.rs) through an INJECTED invoke function: this
 * file imports nothing from Tauri. The six Rust commands (registered, listed in the app manifest and granted to the main window only) are thin
 * wrappers of the same-named `DraftStore<S>` method; the scope travels as three flat string arguments `server`, `company`, `user`:
 *   draft_store_put      { server, company, user, id, data: number[], done: boolean } -> void  (`done` marks a finished draft: purged natively after retention)
 *   draft_store_get      { server, company, user, id }          -> number[]  (a missing id REJECTS with the string "NotFound"; a null result is also read as missing)
 *   draft_store_list     { server, company, user }              -> string[]  (ids, sorted; expired done drafts are purged first)
 *   draft_store_delete   { server, company, user, id }          -> void      (a missing id is not an error)
 *   draft_store_wipe     { server, company, user }              -> void
 *   draft_store_wipe_others { server, company, user }           -> void      (the ACTIVE scope; every other scope is removed)
 * Other native errors are the strings `scope`, `id`, `storage`, `seal`, `too_large`, `unavailable` (mapped to `draft_store_unavailable` here).
 * The record is stored as UTF-8 JSON bytes; the native side only sees opaque bytes plus the `done` flag.
 */

export type TauriInvoke = (command: string, args: Record<string, unknown>) => Promise<unknown>;

export const DRAFT_STORE_COMMANDS = {
  put: "draft_store_put",
  get: "draft_store_get",
  list: "draft_store_list",
  delete: "draft_store_delete",
  wipe: "draft_store_wipe",
  wipeOthers: "draft_store_wipe_others",
} as const;

/** Rust `valid_id`: `[A-Za-z0-9-]`, 1 to 64 characters. Checked here too so an invalid id never reaches the native layer. */
const ID_PATTERN = /^[A-Za-z0-9-]{1,64}$/;
const STATES: readonly DraftSyncState[] = ["pending", "syncing", "conflict", "needs_review", "done"];

export class DraftStoreError extends Error {
  constructor(readonly code: "draft_scope_invalid" | "draft_id_invalid" | "draft_store_unavailable" | "draft_record_corrupt", readonly cause?: unknown) {
    super(code);
  }
}

export interface TauriDraftStoreOptions {
  readonly invoke: TauriInvoke;
  /** Called for a record that cannot be decoded; the record is left in place (never silently deleted) and skipped by `list`. */
  readonly onCorrupt?: (scope: DraftScope, id: string, reason: string) => void;
}

const nativeScope = (s: DraftScope) => ({ server: s.server, company: s.companyId, user: s.userId });
const isNotFound = (e: unknown) => e === "NotFound" || (e instanceof Error && e.message === "NotFound");

function assertScope(scope: DraftScope): void {
  if (!isValidScope(scope)) throw new DraftStoreError("draft_scope_invalid");
}
function assertId(id: string): void {
  if (typeof id !== "string" || !ID_PATTERN.test(id)) throw new DraftStoreError("draft_id_invalid");
}

function isRecord(v: unknown, id: string): v is DraftRecord {
  if (v === null || typeof v !== "object") return false;
  const r = v as Record<string, unknown>;
  const num = (x: unknown) => typeof x === "number" && Number.isFinite(x);
  const nullableNum = (x: unknown) => x === null || num(x);
  return r.id === id && typeof r.docType === "string" && STATES.includes(r.state as DraftSyncState) && num(r.createdAt) && num(r.updatedAt) && num(r.attempts)
    && (r.documentId === null || typeof r.documentId === "string") && nullableNum(r.baseRevision) && (r.documentId === null) === (r.baseRevision === null)
    && (r.lastCode === null || typeof r.lastCode === "string") && nullableNum(r.currentRevision) && typeof r.approvalBlocked === "boolean" && typeof r.maybeDelivered === "boolean";
}

export function createTauriDraftStore(opts: TauriDraftStoreOptions): DraftStore {
  const call = async (command: string, args: Record<string, unknown>): Promise<unknown> => {
    try {
      return await opts.invoke(command, args);
    } catch (e) {
      if (isNotFound(e)) throw e;
      throw new DraftStoreError("draft_store_unavailable", e);
    }
  };

  async function read(scope: DraftScope, id: string): Promise<DraftRecord | null> {
    let raw: unknown;
    try {
      raw = await call(DRAFT_STORE_COMMANDS.get, { ...nativeScope(scope), id });
    } catch (e) {
      if (isNotFound(e)) return null;
      throw e;
    }
    if (raw === null || raw === undefined) return null;
    try {
      if (!Array.isArray(raw)) throw new Error("bytes_expected");
      const parsed: unknown = JSON.parse(new TextDecoder("utf-8", { fatal: true }).decode(Uint8Array.from(raw as number[])));
      if (!isRecord(parsed, id)) throw new Error("shape");
      return parsed;
    } catch (e) {
      opts.onCorrupt?.(scope, id, e instanceof Error ? e.message : "unknown");
      throw new DraftStoreError("draft_record_corrupt", e);
    }
  }

  return {
    async put(scope, draft) {
      assertScope(scope);
      assertId(draft.id);
      const data = Array.from(new TextEncoder().encode(JSON.stringify(draft)));
      await call(DRAFT_STORE_COMMANDS.put, { ...nativeScope(scope), id: draft.id, data, done: draft.state === "done" });
    },
    async get(scope, id) {
      assertScope(scope);
      assertId(id);
      return read(scope, id);
    },
    async list(scope) {
      assertScope(scope);
      const ids = await call(DRAFT_STORE_COMMANDS.list, { ...nativeScope(scope) });
      if (!Array.isArray(ids) || !ids.every((i) => typeof i === "string")) throw new DraftStoreError("draft_store_unavailable");
      const out: DraftRecord[] = [];
      for (const id of ids as string[]) {
        try {
          const rec = await read(scope, id);
          if (rec) out.push(rec);
        } catch (e) {
          if (e instanceof DraftStoreError && e.code === "draft_record_corrupt") continue; // reported through onCorrupt, left in place
          throw e;
        }
      }
      return out.sort((a, b) => a.createdAt - b.createdAt || (a.id < b.id ? -1 : a.id > b.id ? 1 : 0));
    },
    async delete(scope, id) {
      assertScope(scope);
      assertId(id);
      await call(DRAFT_STORE_COMMANDS.delete, { ...nativeScope(scope), id });
    },
    async wipe(scope) {
      assertScope(scope);
      await call(DRAFT_STORE_COMMANDS.wipe, { ...nativeScope(scope) });
    },
    async wipeOthers(active) {
      assertScope(active);
      await call(DRAFT_STORE_COMMANDS.wipeOthers, { ...nativeScope(active) });
    },
  };
}

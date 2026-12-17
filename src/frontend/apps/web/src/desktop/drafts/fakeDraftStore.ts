import { type DraftRecord, type DraftScope, type DraftStore, isValidScope } from "./types";

const scopeKey = (s: DraftScope) => JSON.stringify([s.server, s.companyId, s.userId]);

function assertScope(scope: DraftScope): void {
  if (!isValidScope(scope)) throw new Error("draft_scope_invalid");
}

/** In-memory DraftStore for Web and tests. Never persists; stores structured clones so callers cannot mutate stored state. */
export class InMemoryDraftStore implements DraftStore {
  private readonly scopes = new Map<string, Map<string, DraftRecord>>();

  async put(scope: DraftScope, draft: DraftRecord): Promise<void> {
    assertScope(scope);
    const key = scopeKey(scope);
    const bucket = this.scopes.get(key) ?? new Map<string, DraftRecord>();
    bucket.set(draft.id, structuredClone(draft));
    this.scopes.set(key, bucket);
  }

  async get(scope: DraftScope, id: string): Promise<DraftRecord | null> {
    assertScope(scope);
    const found = this.scopes.get(scopeKey(scope))?.get(id);
    return found ? structuredClone(found) : null;
  }

  async list(scope: DraftScope): Promise<DraftRecord[]> {
    assertScope(scope);
    const all = [...(this.scopes.get(scopeKey(scope))?.values() ?? [])].map((d) => structuredClone(d));
    return all.sort((a, b) => a.createdAt - b.createdAt || (a.id < b.id ? -1 : a.id > b.id ? 1 : 0));
  }

  async delete(scope: DraftScope, id: string): Promise<void> {
    assertScope(scope);
    this.scopes.get(scopeKey(scope))?.delete(id);
  }

  async wipe(scope: DraftScope): Promise<void> {
    assertScope(scope);
    this.scopes.delete(scopeKey(scope));
  }

  async wipeOthers(active: DraftScope): Promise<void> {
    assertScope(active);
    const keep = scopeKey(active);
    for (const key of [...this.scopes.keys()]) if (key !== keep) this.scopes.delete(key);
  }
}

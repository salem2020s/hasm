/**
 * Offline drafts client foundation (Phase 4.7 S3/S4, Q-DSK-001). Non-visual: no UI, no strings, no registration.
 * Contract: docs/api-contracts/offline-drafts.md. Only DRAFTS are stored; nothing here posts, approves or numbers anything.
 */

/** The identity a store is scoped to. All three parts are required; a store never mixes scopes. */
export interface DraftScope {
  /** Server identity (the validated backend origin). */
  readonly server: string;
  readonly companyId: string;
  readonly userId: string;
}

/** Client sync states (PHASE-4.7 S4). */
export type DraftSyncState = "pending" | "syncing" | "conflict" | "needs_review" | "done";

export interface DraftRecord {
  /** Client generated id, also the idempotency key of the online create. */
  readonly id: string;
  /** Registered document type published by the server eligibility list (never hard-coded). */
  readonly docType: string;
  /** Opaque body of the online create/update input; never contains tokens, passwords or licence data. */
  readonly input: unknown;
  /** Set with baseRevision when the draft edits a server draft; both null for a new draft. */
  readonly documentId: string | null;
  readonly baseRevision: number | null;
  readonly state: DraftSyncState;
  readonly createdAt: number;
  readonly updatedAt: number;
  /** Failed attempts since the last user edit (network or transient). */
  readonly attempts: number;
  /** Last server refusal/conflict code, if any. */
  readonly lastCode: string | null;
  /** Server revision reported with draft_conflict. */
  readonly currentRevision: number | null;
  /** True after draft_license_read_only (D-577): the licence is read-only, so the server accepts no new draft or edit. The draft is PRESERVED (pending, never discarded, never needs_review) and is sent again after a reconnect or resume, when the server decides again. The field name is the persisted store schema and is kept. */
  readonly approvalBlocked: boolean;
  /**
   * True from `start` until the server gave a definite answer. While true the request may have reached the server under this id (the
   * idempotency key), so the payload is immutable: an edit would resend the same key with another payload (`idempotency_key_reused`).
   * Use `forkAsNew` to continue from a copy under a new key.
   */
  readonly maybeDelivered: boolean;
}

/** Secure draft store (the Tauri adapter implements it over the native store; the fake is for Web and tests). */
export interface DraftStore {
  put(scope: DraftScope, draft: DraftRecord): Promise<void>;
  get(scope: DraftScope, id: string): Promise<DraftRecord | null>;
  /** Drafts of this scope only, oldest first (createdAt, then id). */
  list(scope: DraftScope): Promise<DraftRecord[]>;
  delete(scope: DraftScope, id: string): Promise<void>;
  /** Removes every draft of the scope (logout / explicit wipe). */
  wipe(scope: DraftScope): Promise<void>;
  /** User switch: removes every draft whose scope differs from the active one. */
  wipeOthers(active: DraftScope): Promise<void>;
}

export function isValidScope(scope: DraftScope): boolean {
  return [scope.server, scope.companyId, scope.userId].every((p) => typeof p === "string" && p.length > 0);
}

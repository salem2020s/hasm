/**
 * C5 WP-C5-2 (docs/evidence/design/CLEARANCE-C5-*.md section 4.2 "Idempotency", 4.5 "transient" and "key reused"): the lifecycle of the cheque write idempotency key. ONE key per open panel, kept across
 * retries of the SAME payload, replaced whenever the payload changes, after a success, after `409 idempotency_key_reused` and after a Reload (the server answers `idempotency_key_reused`
 * for the same actor and key with another payload). Pure: the key source is injected. The key is never shown, logged or put in a URL by this module.
 */
export const IDEMPOTENCY_KEY_PATTERN = /^[A-Za-z0-9._:-]{8,64}$/;
export const isValidIdempotencyKey = (key: string): boolean => IDEMPOTENCY_KEY_PATTERN.test(key);

export interface KeyState {
  readonly key: string | null;
  /** Canonical text of the payload the key was issued for. */
  readonly fingerprint: string | null;
  /** The last attempt ended with an unknown outcome (network failure, 5xx, `concurrent_change`): it may have committed. */
  readonly unknownOutcome: boolean;
}
export const initialKeyState: KeyState = { key: null, fingerprint: null, unknownOutcome: false };

/** Canonical fingerprint of a payload WITHOUT its key: object keys sorted, undefined dropped. */
export function fingerprintOf(payload: Record<string, unknown>): string {
  const sorted = Object.keys(payload).filter((k) => k !== "idempotencyKey" && payload[k] !== undefined).sort().map((k) => [k, payload[k]]);
  return JSON.stringify(sorted);
}

/** The key to send for this payload: the held key while the fingerprint is unchanged, a NEW one otherwise (or when none is held). `makeKey` must return a valid key. */
export function keyFor(state: KeyState, payload: Record<string, unknown>, makeKey: () => string): { key: string; state: KeyState } {
  const fp = fingerprintOf(payload);
  if (state.key !== null && state.fingerprint === fp) return { key: state.key, state };
  const key = makeKey();
  if (!isValidIdempotencyKey(key)) throw new Error("makeKey produced an invalid idempotency key");
  return { key, state: { key, fingerprint: fp, unknownOutcome: state.unknownOutcome } };
}

/** After a 2xx (including an idempotent replay): the key is spent. */
export const afterSuccess = (): KeyState => initialKeyState;
/** After `409 idempotency_key_reused`: the same key would repeat the refusal, so it is renewed before the action is offered again. */
export const afterKeyReused = (): KeyState => initialKeyState;
/** After Reload of the cheque (revision conflict): a NEW key is used. */
export const afterReload = (): KeyState => initialKeyState;
/** After a transient failure the key is KEPT (a same-key, same-payload retry is safe) and the outcome is marked unknown. */
export const afterTransient = (s: KeyState): KeyState => ({ ...s, unknownOutcome: true });
/** After a definitive refusal that leaves the form open (field errors, conflict): the key stays, the outcome is known. */
export const afterRefusal = (s: KeyState): KeyState => ({ ...s, unknownOutcome: false });

/** 4.5 "transient": the warning `lwb1.chqw.warn.unknownOutcome` is required when the user CHANGED the payload after an unknown outcome (a second registration could result). */
export function needsUnknownOutcomeWarning(state: KeyState, payload: Record<string, unknown>): boolean {
  return state.unknownOutcome && state.fingerprint !== null && state.fingerprint !== fingerprintOf(payload);
}

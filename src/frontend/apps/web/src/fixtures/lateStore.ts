import { createMemoryPreferenceStore, type PreferenceStore, type PreferenceSync } from "@hasm/ui";

/** A server-backed-looking store whose load ends later (test fixture): `status` is "loading" until `finishLoad()`. */
export function PreferenceSyncStub(initial: Record<string, unknown>) {
  const mem = createMemoryPreferenceStore(initial);
  let status: PreferenceSync["status"] = "loading";
  const store = { ...mem, get status() { return status; }, attach: async () => undefined, detach: () => undefined, flush: async () => true } as unknown as PreferenceStore & PreferenceSync;
  return { store, finishLoad: () => { status = "synced"; } };
}

import { isTauri } from "./platform";

/**
 * Desktop adapter for the backend address (4.5 E10, Q-DSK-002). The only platform-specific part of the feature: where the one validated origin is stored.
 * The native layer owns the storage (a file in the application's config directory), re-validates the origin, and builds the window's `connect-src`
 * policy from it at the next start, so the policy stays as tight as a build-time one. The web build never calls this.
 */
const core = () => import("@tauri-apps/api/core");

/** The stored origin, or null when none was ever chosen (first run). Rejects when the native layer cannot be asked. */
export async function readStoredBackendOrigin(): Promise<string | null> {
  if (!isTauri()) return null;
  const { invoke } = await core();
  return (await invoke<string | null>("get_backend_origin")) ?? null;
}

/** Stores the origin natively and restarts the application so the new policy applies (the call normally does not return). Rejects with the native refusal code. */
export async function storeBackendOrigin(origin: string): Promise<void> {
  const { invoke } = await core();
  await invoke("set_backend_origin", { origin });
}

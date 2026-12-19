/**
 * Backend address rules for the desktop first-run dialog (4.5 E10, Q-DSK-002). Business-neutral and platform-free: the shared dialog and the tests use it,
 * and the native layer (src/desktop/src-tauri) enforces the SAME rules again, because the frontend alone is never the security boundary.
 * One origin only: https, or http for a loopback host (local development / standalone installation); no credentials, no path, query or fragment.
 */
export type BackendAddressError = "empty" | "invalid" | "scheme" | "credentials" | "path";
export type BackendAddressResult = { ok: true; origin: string } | { ok: false; code: BackendAddressError };

const LOOPBACK = new Set(["localhost", "127.0.0.1", "[::1]"]);

/** Same host rules as the native validator (backend_origin.rs): lower-case letters, digits, dots and hyphens (punycode for IDN), no leading or trailing dot or hyphen (so no trailing-dot FQDN), at most 253 characters; the only IPv6 literal is loopback. */
function validHost(host: string): boolean {
  if (host === "[::1]") return true;
  return host.length > 0 && host.length <= 253 && /^[a-z0-9.-]+$/.test(host) && !/^[.-]|[.-]$/.test(host);
}

export function validateBackendAddress(input: string): BackendAddressResult {
  const text = input.trim();
  if (text === "") return { ok: false, code: "empty" };
  // A scheme-less entry ("server.example.com") is not guessed: the user types the full https address.
  if (!/^[a-z][a-z0-9+.-]*:\/\//i.test(text)) return { ok: false, code: "scheme" };
  let url: URL;
  try { url = new URL(text); } catch { return { ok: false, code: "invalid" }; }
  if (url.protocol !== "https:" && !(url.protocol === "http:" && LOOPBACK.has(url.hostname))) return { ok: false, code: "scheme" };
  if (url.username !== "" || url.password !== "") return { ok: false, code: "credentials" };
  if (!validHost(url.hostname) || url.port === "0") return { ok: false, code: "invalid" };
  if ((url.pathname !== "" && url.pathname !== "/") || url.search !== "" || url.hash !== "") return { ok: false, code: "path" };
  return { ok: true, origin: url.origin };
}

/** API base URL: the environment (VITE_API_BASE_URL) or a local development default; the Windows desktop client replaces it once with its stored origin before the app renders (desktopBackend.ts, E10). */
export let apiBaseUrl: string = import.meta.env.VITE_API_BASE_URL ?? "https://localhost:7241";
export function configureApiBaseUrl(origin: string): void { apiBaseUrl = origin; }

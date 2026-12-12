import { mkdirSync, writeFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import react from "@vitejs/plugin-react";
import type { Plugin } from "vite";
import { loadEnv } from "vite";
import { defineConfig } from "vitest/config";

const relativeApiOrigin = "https://hasm.invalid";

// SEC-SA-08: Content-Security-Policy for Web client hosting. It is delivered as an HTTP header (vite preview, and the sidecar
// file dist-hosting/content-security-policy.txt for the static host), NEVER inside index.html: the Web build and the Tauri
// rebuild must stay byte-identical (one shared frontend; tools/verify/inspect-production-artifacts.cjs). The desktop CSP stays
// authoritative in src/desktop/src-tauri/tauri.conf.json. The sidecar is outside dist/, so it is not an embedded asset.
function webCspPolicy(apiBaseUrl: string | undefined): string {
  const api = new URL(apiBaseUrl ?? "https://localhost:7241", relativeApiOrigin);
  if (api.protocol !== "https:" && api.protocol !== "http:") throw new Error("HASM API requires an HTTP or HTTPS URL.");
  const apiSource = api.origin === relativeApiOrigin ? "" : ` ${api.origin}`;
  return [
    "default-src 'self'",
    "frame-ancestors 'none'",
    "object-src 'none'",
    "base-uri 'none'",
    "form-action 'self'",
    "style-src 'self' 'unsafe-inline'",
    "img-src 'self' data: blob:",
    `connect-src 'self'${apiSource}`,
  ].join("; ");
}

function webCspSidecar(policy: string): Plugin {
  return {
    name: "hasm-web-csp-sidecar",
    apply: "build",
    closeBundle() {
      const dir = fileURLToPath(new URL("./dist-hosting", import.meta.url));
      mkdirSync(dir, { recursive: true });
      writeFileSync(`${dir}/content-security-policy.txt`, `Content-Security-Policy: ${policy}\nX-Frame-Options: DENY\n`);
    },
  };
}

// Fixed port: the Tauri shell loads this dev server (see src/desktop/src-tauri/tauri.conf.json).
export default defineConfig(({ mode }) => {
  const policy = webCspPolicy(loadEnv(mode, process.cwd(), "VITE_").VITE_API_BASE_URL);
  return {
  plugins: [react(), webCspSidecar(policy)],
  preview: { headers: { "Content-Security-Policy": policy, "X-Frame-Options": "DENY" } },
  clearScreen: false,
  server: {
    port: 5173,
    strictPort: true,
    // Dev-server file access is limited to the frontend workspace and the official branding folder only
    // (not the whole repository, so docs/, backend config, .env files etc. are never served).
    fs: {
      allow: [
        fileURLToPath(new URL("../..", import.meta.url)),
        fileURLToPath(new URL("../../../../assets/branding", import.meta.url)),
      ],
    },
  },
  test: { environment: "jsdom", setupFiles: ["./src/test-setup.ts"] },
};
});

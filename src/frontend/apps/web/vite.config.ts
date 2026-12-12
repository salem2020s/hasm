import { fileURLToPath } from "node:url";
import react from "@vitejs/plugin-react";
import type { Plugin } from "vite";
import { defineConfig } from "vitest/config";

const relativeApiOrigin = "https://hasm.invalid";

function webCsp(): Plugin {
  let policy = "";
  return {
    name: "hasm-web-csp",
    apply: "build",
    configResolved({ env }) {
      // Tauri supplies this variable to beforeBuildCommand and applies its own WebView CSP.
      if (process.env.TAURI_ENV_PLATFORM) return;
      const api = new URL(env.VITE_API_BASE_URL ?? "https://localhost:7241", relativeApiOrigin);
      if (api.protocol !== "https:" && api.protocol !== "http:") throw new Error("HASM API requires an HTTP or HTTPS URL.");
      const apiSource = api.origin === relativeApiOrigin ? "" : ` ${api.origin}`;
      policy = [
        "default-src 'self'",
        "object-src 'none'",
        "base-uri 'none'",
        "form-action 'self'",
        "style-src 'self' 'unsafe-inline'",
        "img-src 'self' data: blob:",
        `connect-src 'self'${apiSource}`,
      ].join("; ");
    },
    transformIndexHtml: {
      order: "pre",
      handler() {
        return policy ? [{ tag: "meta", attrs: { "http-equiv": "Content-Security-Policy", content: policy }, injectTo: "head-prepend" }] : [];
      },
    },
  };
}

// Fixed port: the Tauri shell loads this dev server (see src/desktop/src-tauri/tauri.conf.json).
export default defineConfig({
  plugins: [react(), webCsp()],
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
});

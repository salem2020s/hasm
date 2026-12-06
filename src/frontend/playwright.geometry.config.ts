import { defineConfig, devices } from "@playwright/test";

// RM-2 geometry gate (CI check `ui-geometry`, npm run test:geometry). Same deterministic setup as playwright.qa.config.ts (production bundle served by vite preview, in-memory MockApi, fixed clock, UTC, en-US browser locale,
// reduced motion, animations and caret disabled, device scale factor 1) but it ASSERTS geometry (e2e-geometry/known-gaps.json pins the open design-fidelity gaps). No pixel baselines. Screenshots: qa-artifacts/geometry (artifact only).
const { defaultBrowserType: _d, ...chrome } = devices["Desktop Chrome"]!;
export default defineConfig({
  testDir: "./e2e-geometry",
  tsconfig: "./e2e-geometry/tsconfig.json",   // pinned and without `paths`: no path alias can redirect an import of the gate
  globalSetup: "./e2e-geometry/global-setup.ts",
  timeout: 90_000,
  retries: 0,
  captureGitInfo: { commit: false, diff: false },
  forbidOnly: !!process.env.CI,
  workers: Number(process.env.QA_WORKERS ?? 2),
  reporter: [["list"]],
  use: {
    baseURL: "http://127.0.0.1:4173", ...chrome, channel: process.env.E2E_CHANNEL ?? "chromium",
    contextOptions: { reducedMotion: "reduce" },
    launchOptions: process.env.QA_CHROMIUM_PATH ? { executablePath: process.env.QA_CHROMIUM_PATH } : {},
    locale: "en-US", timezoneId: "UTC", colorScheme: "light", deviceScaleFactor: 1,
  },
  webServer: {
    command: "npm run build && npm run preview -w @hasm/web -- --host 127.0.0.1 --port 4173 --strictPort",
    url: "http://127.0.0.1:4173",
    timeout: 240_000,
    reuseExistingServer: false,
    env: { VITE_API_BASE_URL: "http://127.0.0.1:9", VITE_E2E_WORKSPACE: "1", VITE_E2E_LOCATE: "1" },
  },
});

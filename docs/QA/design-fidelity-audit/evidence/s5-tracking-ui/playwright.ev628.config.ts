import { defineConfig, devices } from "@playwright/test";
const { defaultBrowserType: _d, ...chrome } = devices["Desktop Chrome"]!;
export default defineConfig({
  testDir: "./e2e-ev628", timeout: 240_000, retries: 0, workers: 1, captureGitInfo: { commit: false, diff: false }, reporter: [["list"]],
  use: { baseURL: "http://127.0.0.1:4173", ...chrome, channel: "chromium", locale: "en-US", timezoneId: "UTC", contextOptions: { reducedMotion: "reduce" },
    launchOptions: { executablePath: process.env.QA_CHROMIUM_PATH } },
  webServer: { command: "npm run build && npm run preview -w @hasm/web -- --host 127.0.0.1 --port 4173 --strictPort", url: "http://127.0.0.1:4173", timeout: 240_000, reuseExistingServer: false, env: { VITE_API_BASE_URL: "http://127.0.0.1:9", VITE_E2E_WORKSPACE: "1" } },
});

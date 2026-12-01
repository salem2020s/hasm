import base from "./playwright.config";
import { defineConfig } from "@playwright/test";
export default defineConfig({ ...base, use: { ...base.use, channel: undefined, launchOptions: { executablePath: "/opt/pw-browsers/chromium", args: ["--no-sandbox"] } } });

import { defineConfig } from "@playwright/test";

// Visual fixtures use mocked API only; never run the operational E2E setup.
export default defineConfig({
  testDir: ".", testMatch: "purchases-form-visual.spec.ts", workers: 1,
  reporter: "list", timeout: 45000, use: { browserName: "chromium", headless: true },
});

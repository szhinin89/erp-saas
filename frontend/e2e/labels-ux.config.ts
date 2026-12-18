import { defineConfig } from "@playwright/test";
export default defineConfig({ testDir: ".", testMatch: "labels-ux.spec.ts", outputDir: "../test-results/labels-ux-run", workers: 1, reporter: "list", timeout: 60000, use: { browserName: "chromium", headless: true } });
